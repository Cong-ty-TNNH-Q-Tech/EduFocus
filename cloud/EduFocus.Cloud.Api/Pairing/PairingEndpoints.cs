using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Pairing;

public static class PairingEndpoints
{
    private const int PairingLifetimeMinutes = 10;
    private const int MaxClaimAttempts = 5;
    private const int MaxCodeAttempts = 5;
    private const int MaxInstallationIdLength = 128;

    public static IEndpointRouteBuilder MapPairingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/pairing");

        group.MapPost("/sessions", CreateSessionAsync)
            .RequireRateLimiting(RateLimitPolicies.PairingCreate)
            .AllowAnonymous();

        group.MapPost("/claim", ClaimAsync)
            .RequireRateLimiting(RateLimitPolicies.PairingClaim)
            .AllowAnonymous();

        group.MapGet("/sessions/{sessionId:guid}", GetSessionStatusAsync)
            .RequireAuthorization(AuthorizationPolicies.Sync)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> CreateSessionAsync(
        HttpContext httpContext,
        CloudDbContext db,
        PairingCodeHasher codeHasher,
        IFamilyEntitlementEvaluator entitlementEvaluator,
        TimeProvider timeProvider,
        IOptions<CloudApiOptions> apiOptions,
        CancellationToken cancellationToken)
    {
        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        CreatePairingSessionRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<CreatePairingSessionRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        var desktopName = request.DesktopName?.Trim();
        if (string.IsNullOrWhiteSpace(desktopName) || desktopName.Length > 128)
        {
            return ApiResults.InvalidRequest("Tên thiết bị không hợp lệ.");
        }

        var platform = request.Platform?.Trim();
        if (string.IsNullOrWhiteSpace(platform) || platform.Length > 32)
        {
            return ApiResults.InvalidRequest("Nền tảng không hợp lệ.");
        }

        var appVersion = request.AppVersion?.Trim();
        if (appVersion is { Length: > 32 })
        {
            return ApiResults.InvalidRequest("Phiên bản ứng dụng không hợp lệ.");
        }

        var installationId = request.InstallationId?.Trim();
        if (installationId is not null
            && (installationId.Length > MaxInstallationIdLength || installationId.Any(char.IsControl)))
        {
            return ApiResults.InvalidRequest("Mã cài đặt thiết bị không hợp lệ.");
        }

        if (!TimeZones.TryNormalize(request.TimeZoneId, out var timeZoneId))
        {
            return ApiResults.InvalidTimeZone();
        }

        var authHeader = httpContext.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(authHeader) && httpContext.User.Identity?.IsAuthenticated != true)
        {
            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "unauthorized",
                "Thiết bị chưa được xác thực.");
        }

        var now = timeProvider.GetUtcNow();
        var cloudBaseUrl = apiOptions.Value.PublicBaseUrl.TrimEnd('/');

        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return await CreateSessionForExistingFamilyAsync(
                httpContext,
                db,
                codeHasher,
                entitlementEvaluator,
                desktopName,
                platform,
                appVersion,
                authHeader,
                cloudBaseUrl,
                now,
                cancellationToken);
        }

        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);

        var family = new Family
        {
            Id = Guid.NewGuid(),
            CreatedAtUtc = now,
            TimeZoneId = timeZoneId,
        };
        var desktop = new Device
        {
            Id = Guid.NewGuid(),
            FamilyId = family.Id,
            Kind = DeviceKind.Desktop,
            DisplayName = desktopName,
            Platform = platform,
            AppVersion = appVersion,
            CreatedAtUtc = now,
            LastSeenAtUtc = now,
        };
        var (desktopToken, desktopTokenHash) = DeviceTokenService.Create(DeviceKind.Desktop);
        var desktopTokenEntity = new DeviceToken
        {
            Id = Guid.NewGuid(),
            DeviceId = desktop.Id,
            TokenHash = desktopTokenHash,
            Scopes = DeviceScopes.Desktop,
            CreatedAtUtc = now,
        };

        var code = PairingCode.Create();
        var session = new PairingSession
        {
            Id = Guid.NewGuid(),
            FamilyId = family.Id,
            DesktopDeviceId = desktop.Id,
            CodeHash = codeHasher.Hash(code),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(PairingLifetimeMinutes),
        };

        db.Families.Add(family);
        db.Devices.Add(desktop);
        db.DeviceTokens.Add(desktopTokenEntity);
        db.PairingSessions.Add(session);
        db.NotificationPreferences.Add(new NotificationPreference
        {
            FamilyId = family.Id,
            TimeZoneId = timeZoneId,
            UpdatedAtUtc = now,
        });

        if (!string.IsNullOrWhiteSpace(installationId))
        {
            var anchorHash = codeHasher.Hash("trial-anchor:" + installationId);
            var anchorJson = JsonSerializer.Serialize(new { anchor = anchorHash }, ApiJson.Options);
            var earliestAnchorUtc = await db.CloudAuditLogs
                .AsNoTracking()
                .Where(a => a.Action == FamilyEntitlementEvaluator.PairingInstallationAnchorAction
                    && a.MetadataJson == anchorJson)
                .OrderBy(a => a.CreatedAtUtc)
                .Select(a => (DateTimeOffset?)a.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (earliestAnchorUtc is { } firstSeenAtUtc && firstSeenAtUtc < now)
            {
                db.CloudAuditLogs.Add(new CloudAuditLog
                {
                    Id = Guid.NewGuid(),
                    FamilyId = family.Id,
                    ActorDeviceId = desktop.Id,
                    Action = FamilyEntitlementEvaluator.TrialInheritedAnchorAction,
                    MetadataJson = "{}",
                    CreatedAtUtc = firstSeenAtUtc,
                });
            }
            else
            {
                db.CloudAuditLogs.Add(new CloudAuditLog
                {
                    Id = Guid.NewGuid(),
                    FamilyId = null,
                    ActorDeviceId = null,
                    Action = FamilyEntitlementEvaluator.PairingInstallationAnchorAction,
                    MetadataJson = anchorJson,
                    CreatedAtUtc = now,
                });
            }
        }

        db.CloudAuditLogs.Add(CloudAudit.Create(
            family.Id,
            desktop.Id,
            "PairingCreated",
            now,
            new { sessionId = session.Id }));

        await SaveWithCodeCollisionRetryAsync(db, codeHasher, session, () => code = PairingCode.Create(), () => code, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var pairingUri = PairingUri.Build(cloudBaseUrl, session.Id, code);

        return Results.Ok(new PairingSessionResponse(
            session.Id,
            code,
            pairingUri,
            session.ExpiresAtUtc,
            desktopToken,
            cloudBaseUrl));
    }

    private static async Task<IResult> CreateSessionForExistingFamilyAsync(
        HttpContext httpContext,
        CloudDbContext db,
        PairingCodeHasher codeHasher,
        IFamilyEntitlementEvaluator entitlementEvaluator,
        string desktopName,
        string platform,
        string? appVersion,
        string authHeader,
        string cloudBaseUrl,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingFamilyId = httpContext.User.FamilyId();
        var callerDeviceId = httpContext.User.DeviceId();
        var callerKind = httpContext.User.DeviceKind();

        if (callerKind != DeviceKind.Desktop)
        {
            return ApiResults.Forbidden(
                "Chỉ máy tính học sinh mới được khởi tạo mã ghép nối. Để thêm máy tính thứ hai, hãy mở EduFocus trên máy tính mới rồi dùng ứng dụng Phụ huynh quét mã QR.");
        }

        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);

        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == existingFamilyId && f.DeletedAtUtc == null, cancellationToken);
        if (family is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "unauthorized",
                "Gia đình không tồn tại hoặc đã bị xóa.");
        }

        var entitlement = await entitlementEvaluator.EvaluateFamilyAsync(existingFamilyId, cancellationToken);

        var desktop = await db.Devices
            .FirstOrDefaultAsync(
                d => d.Id == callerDeviceId
                    && d.FamilyId == existingFamilyId
                    && d.Kind == DeviceKind.Desktop
                    && d.RevokedAtUtc == null,
                cancellationToken);
        if (desktop is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "unauthorized",
                "Thiết bị máy tính đã bị thu hồi.");
        }

        var activeMobileCount = await db.Devices
            .CountAsync(
                d => d.FamilyId == existingFamilyId
                    && d.Kind == DeviceKind.Mobile
                    && d.RevokedAtUtc == null,
                cancellationToken);
        if (entitlement is not null && activeMobileCount >= entitlement.MaxMobileDevices)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.Error(
                StatusCodes.Status409Conflict,
                "device_limit_reached",
                $"Gói hiện tại chỉ hỗ trợ tối đa {entitlement.MaxMobileDevices} điện thoại phụ huynh. Hãy thu hồi thiết bị cũ hoặc nâng cấp gói.");
        }

        desktop.DisplayName = desktopName;
        desktop.Platform = platform;
        if (!string.IsNullOrWhiteSpace(appVersion))
        {
            desktop.AppVersion = appVersion;
        }

        desktop.LastSeenAtUtc = now;

        await db.PairingSessions
            .Where(s => s.DesktopDeviceId == desktop.Id && s.ClaimedAtUtc == null && s.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.ExpiresAtUtc, now),
                cancellationToken);

        var code = PairingCode.Create();
        var session = new PairingSession
        {
            Id = Guid.NewGuid(),
            FamilyId = existingFamilyId,
            DesktopDeviceId = desktop.Id,
            CodeHash = codeHasher.Hash(code),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(PairingLifetimeMinutes),
        };
        db.PairingSessions.Add(session);
        db.CloudAuditLogs.Add(CloudAudit.Create(
            existingFamilyId,
            desktop.Id,
            "PairingCreated",
            now,
            new { sessionId = session.Id, attachedExistingFamily = true }));

        await SaveWithCodeCollisionRetryAsync(db, codeHasher, session, () => code = PairingCode.Create(), () => code, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var existingBearerToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;
        var pairingUri = PairingUri.Build(cloudBaseUrl, session.Id, code);

        return Results.Ok(new PairingSessionResponse(
            session.Id,
            code,
            pairingUri,
            session.ExpiresAtUtc,
            existingBearerToken,
            cloudBaseUrl));
    }

    private static async Task SaveWithCodeCollisionRetryAsync(
        CloudDbContext db,
        PairingCodeHasher codeHasher,
        PairingSession session,
        Action regenerateCode,
        Func<string> currentCode,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt < MaxCodeAttempts - 1)
            {
                regenerateCode();
                session.CodeHash = codeHasher.Hash(currentCode());
            }
        }
    }

    private static async Task<IResult> ClaimAsync(
        HttpContext httpContext,
        CloudDbContext db,
        PairingCodeHasher codeHasher,
        IFamilyEntitlementEvaluator entitlementEvaluator,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        ClaimPairingRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<ClaimPairingRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (!PairingCode.TryNormalize(request.Code, out var normalizedCode))
        {
            return ApiResults.PairingUnavailable();
        }

        var deviceName = request.DeviceName?.Trim();
        if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Length > 128)
        {
            return ApiResults.InvalidRequest("Tên thiết bị không hợp lệ.");
        }

        var platform = request.Platform?.Trim();
        if (string.IsNullOrWhiteSpace(platform) || platform.Length > 32)
        {
            return ApiResults.InvalidRequest("Nền tảng không hợp lệ.");
        }

        var appVersion = request.AppVersion?.Trim();
        if (appVersion is { Length: > 32 })
        {
            return ApiResults.InvalidRequest("Phiên bản ứng dụng không hợp lệ.");
        }

        // Note: ClaimAsync inherits the student desktop's Family.TimeZoneId rather than using
        // the phone's optional TimeZoneId, so Android OEM / offset-only IDs (e.g. "GMT+07:00")
        // must never reject a valid pairing claim with HTTP 400 (#223).
        _ = TimeZones.TryNormalize(request.TimeZoneId, out _);

        var authHeader = httpContext.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(authHeader) && httpContext.User.Identity?.IsAuthenticated != true)
        {
            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "unauthorized",
                "Thiết bị chưa được xác thực.");
        }

        var now = timeProvider.GetUtcNow();
        var codeHash = codeHasher.Hash(normalizedCode);
        var legacyCodeHash = PairingCode.Hash(normalizedCode);
        PairingSession? session;
        if (!string.IsNullOrWhiteSpace(request.SessionId))
        {
            if (!Guid.TryParse(request.SessionId, out var requestedSessionId))
            {
                return ApiResults.PairingUnavailable();
            }

            session = await db.PairingSessions
                .FirstOrDefaultAsync(s => s.Id == requestedSessionId, cancellationToken);
            if (session is null)
            {
                return ApiResults.PairingUnavailable();
            }

            if (!codeHasher.VerifyConstantTime(session.CodeHash, normalizedCode))
            {
                await IncrementAttemptAsync(db, session.Id, cancellationToken);
                return ApiResults.PairingUnavailable();
            }
        }
        else
        {
            session = await db.PairingSessions
                .FirstOrDefaultAsync(
                    s => (s.CodeHash == codeHash || s.CodeHash == legacyCodeHash) && s.ClaimedAtUtc == null,
                    cancellationToken);
            if (session is null)
            {
                return ApiResults.PairingUnavailable();
            }
        }

        if (session.ClaimedAtUtc is not null
            || session.ExpiresAtUtc <= now
            || session.AttemptCount >= MaxClaimAttempts)
        {
            return ApiResults.PairingUnavailable();
        }

        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);

        var desktop = await db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == session.DesktopDeviceId, cancellationToken);
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == session.FamilyId, cancellationToken);
        if (desktop is null || desktop.RevokedAtUtc is not null || family is null || family.DeletedAtUtc is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.PairingUnavailable();
        }

        // If an already-authenticated parent phone (family:admin) claims a pairing session:
        // - If session belongs to the SAME Family, handle idempotently without creating a duplicate Mobile row.
        // - If session belongs to a brand-new standalone Desktop shell Family, adopt that Desktop into the
        //   parent's existing Family while enforcing MaxDesktopDevices and inheriting any trial anchors (#234).
        if (httpContext.User.Identity?.IsAuthenticated == true
            && httpContext.User.DeviceKind() == DeviceKind.Mobile
            && httpContext.User.HasClaim(DeviceScopes.ClaimType, DeviceScopes.FamilyAdmin))
        {
            var callerFamilyId = httpContext.User.FamilyId();
            var callerMobileId = httpContext.User.DeviceId();
            var callerMobile = await db.Devices
                .FirstOrDefaultAsync(
                    d => d.Id == callerMobileId
                        && d.FamilyId == callerFamilyId
                        && d.Kind == DeviceKind.Mobile
                        && d.RevokedAtUtc == null,
                    cancellationToken);
            if (callerMobile is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status401Unauthorized,
                    "unauthorized",
                    "Thiết bị điện thoại đã bị thu hồi.");
            }

            var existingMobileBearer = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authHeader["Bearer ".Length..].Trim()
                : string.Empty;

            if (callerFamilyId == family.Id)
            {
                callerMobile.DisplayName = deviceName;
                callerMobile.Platform = platform;
                if (!string.IsNullOrWhiteSpace(appVersion))
                {
                    callerMobile.AppVersion = appVersion;
                }

                callerMobile.LastSeenAtUtc = now;

                var claimedSameFamily = await db.PairingSessions
                    .Where(s => s.Id == session.Id
                        && s.ClaimedAtUtc == null
                        && s.ExpiresAtUtc > now
                        && s.AttemptCount < MaxClaimAttempts)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(s => s.ClaimedAtUtc, now)
                            .SetProperty(s => s.ClaimedByDeviceId, callerMobileId),
                        cancellationToken);
                if (claimedSameFamily == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ApiResults.PairingUnavailable();
                }

                db.CloudAuditLogs.Add(CloudAudit.Create(
                    family.Id,
                    callerMobileId,
                    "PairingClaimed",
                    now,
                    new { sessionId = session.Id, mobileDeviceId = callerMobileId, idempotentExistingMobile = true }));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Results.Ok(new ClaimPairingResponse(
                    existingMobileBearer,
                    family.Id,
                    callerMobileId,
                    desktop.DisplayName,
                    family.TimeZoneId,
                    now));
            }

            var callerFamily = await db.Families
                .AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == callerFamilyId && f.DeletedAtUtc == null, cancellationToken);
            var shellHasMobiles = await db.Devices
                .AnyAsync(d => d.FamilyId == family.Id && d.Kind == DeviceKind.Mobile, cancellationToken);
            var shellHasSubscription = await db.FamilySubscriptions
                .AnyAsync(s => s.FamilyId == family.Id, cancellationToken);

            if (callerFamily is not null && !shellHasMobiles && !shellHasSubscription)
            {
                var callerEntitlement = await entitlementEvaluator.EvaluateFamilyAsync(callerFamilyId, cancellationToken);
                var activeDesktopsInCallerFamily = await db.Devices
                    .CountAsync(
                        d => d.FamilyId == callerFamilyId
                            && d.Kind == DeviceKind.Desktop
                            && d.RevokedAtUtc == null,
                        cancellationToken);
                if (callerEntitlement is not null && activeDesktopsInCallerFamily >= callerEntitlement.MaxDesktopDevices)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ApiResults.Error(
                        StatusCodes.Status409Conflict,
                        "device_limit_reached",
                        $"Gói hiện tại chỉ hỗ trợ tối đa {callerEntitlement.MaxDesktopDevices} máy tính học sinh. Hãy thu hồi máy tính cũ hoặc nâng cấp gói.");
                }

                callerMobile.LastSeenAtUtc = now;

                var adopted = await db.PairingSessions
                    .Where(s => s.Id == session.Id
                        && s.ClaimedAtUtc == null
                        && s.ExpiresAtUtc > now
                        && s.AttemptCount < MaxClaimAttempts)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(s => s.FamilyId, callerFamilyId)
                            .SetProperty(s => s.ClaimedAtUtc, now)
                            .SetProperty(s => s.ClaimedByDeviceId, callerMobileId),
                        cancellationToken);
                if (adopted == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ApiResults.PairingUnavailable();
                }

                await db.Devices
                    .Where(d => d.Id == desktop.Id && d.FamilyId == family.Id)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(d => d.FamilyId, callerFamilyId),
                        cancellationToken);
                await db.DeviceProtectionStates
                    .Where(s => s.DeviceId == desktop.Id && s.FamilyId == family.Id)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(s => s.FamilyId, callerFamilyId),
                        cancellationToken);
                await db.CloudAuditLogs
                    .Where(a => a.FamilyId == family.Id
                        && a.Action == FamilyEntitlementEvaluator.TrialInheritedAnchorAction)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(a => a.FamilyId, callerFamilyId),
                        cancellationToken);

                if (family.CreatedAtUtc < callerFamily.CreatedAtUtc)
                {
                    db.CloudAuditLogs.Add(new CloudAuditLog
                    {
                        Id = Guid.NewGuid(),
                        FamilyId = callerFamilyId,
                        ActorDeviceId = desktop.Id,
                        Action = FamilyEntitlementEvaluator.TrialInheritedAnchorAction,
                        MetadataJson = "{}",
                        CreatedAtUtc = family.CreatedAtUtc,
                    });
                }

                await db.NotificationPreferences
                    .Where(p => p.FamilyId == family.Id)
                    .ExecuteDeleteAsync(cancellationToken);
                await db.Families
                    .Where(f => f.Id == family.Id && f.DeletedAtUtc == null)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(f => f.DeletedAtUtc, now),
                        cancellationToken);

                db.CloudAuditLogs.Add(CloudAudit.Create(
                    callerFamilyId,
                    callerMobileId,
                    "PairingClaimed",
                    now,
                    new { sessionId = session.Id, desktopDeviceId = desktop.Id, adoptedIntoExistingFamily = true }));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Results.Ok(new ClaimPairingResponse(
                    existingMobileBearer,
                    callerFamilyId,
                    callerMobileId,
                    desktop.DisplayName,
                    callerFamily.TimeZoneId,
                    now));
            }
        }

        var entitlement = await entitlementEvaluator.EvaluateFamilyAsync(family.Id, cancellationToken);
        if (entitlement is not null)
        {
            var activeMobileCount = await db.Devices
                .CountAsync(
                    d => d.FamilyId == family.Id
                        && d.Kind == DeviceKind.Mobile
                        && d.RevokedAtUtc == null,
                    cancellationToken);
            if (activeMobileCount >= entitlement.MaxMobileDevices)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "device_limit_reached",
                    $"Gói hiện tại chỉ hỗ trợ tối đa {entitlement.MaxMobileDevices} điện thoại phụ huynh. Hãy thu hồi thiết bị cũ hoặc nâng cấp gói.");
            }

            var activeDesktopCount = await db.Devices
                .CountAsync(
                    d => d.FamilyId == family.Id
                        && d.Kind == DeviceKind.Desktop
                        && d.RevokedAtUtc == null,
                    cancellationToken);
            if (activeDesktopCount > entitlement.MaxDesktopDevices)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "device_limit_reached",
                    $"Gói hiện tại chỉ hỗ trợ tối đa {entitlement.MaxDesktopDevices} máy tính học sinh. Hãy thu hồi máy tính cũ hoặc nâng cấp gói.");
            }
        }

        var mobile = new Device
        {
            Id = Guid.NewGuid(),
            FamilyId = family.Id,
            Kind = DeviceKind.Mobile,
            DisplayName = deviceName,
            Platform = platform,
            AppVersion = appVersion,
            CreatedAtUtc = now,
            LastSeenAtUtc = now,
        };
        var (mobileToken, mobileTokenHash) = DeviceTokenService.Create(DeviceKind.Mobile);
        var mobileTokenEntity = new DeviceToken
        {
            Id = Guid.NewGuid(),
            DeviceId = mobile.Id,
            TokenHash = mobileTokenHash,
            Scopes = DeviceScopes.Mobile,
            CreatedAtUtc = now,
        };

        db.Devices.Add(mobile);
        db.DeviceTokens.Add(mobileTokenEntity);
        db.CloudAuditLogs.Add(CloudAudit.Create(
            family.Id,
            desktop.Id,
            "PairingClaimed",
            now,
            new { sessionId = session.Id, mobileDeviceId = mobile.Id }));
        await db.SaveChangesAsync(cancellationToken);

        var claimed = await db.PairingSessions
            .Where(s => s.Id == session.Id
                && s.ClaimedAtUtc == null
                && s.ExpiresAtUtc > now
                && s.AttemptCount < MaxClaimAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(s => s.ClaimedAtUtc, now)
                    .SetProperty(s => s.ClaimedByDeviceId, mobile.Id),
                cancellationToken);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.PairingUnavailable();
        }

        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new ClaimPairingResponse(
            mobileToken,
            family.Id,
            mobile.Id,
            desktop.DisplayName,
            family.TimeZoneId,
            now));
    }

    private static async Task<IResult> GetSessionStatusAsync(
        Guid sessionId,
        CloudDbContext db,
        HttpContext httpContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var deviceId = httpContext.User.DeviceId();
        var session = await db.PairingSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.Id == sessionId && s.DesktopDeviceId == deviceId,
                cancellationToken);
        if (session is null)
        {
            return ApiResults.NotFound();
        }

        string? mobileName = null;
        if (session.ClaimedByDeviceId is { } mobileDeviceId)
        {
            mobileName = await db.Devices
                .AsNoTracking()
                .Where(d => d.Id == mobileDeviceId)
                .Select(d => d.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        var status = session.ClaimedAtUtc is not null
            ? PairingSessionStatus.Claimed
            : session.ExpiresAtUtc <= now
                ? PairingSessionStatus.Expired
                : PairingSessionStatus.Pending;

        return Results.Ok(new PairingSessionStatusResponse(
            session.Id,
            status,
            session.ExpiresAtUtc,
            session.ClaimedAtUtc,
            mobileName,
            session.ClaimedByDeviceId));
    }

    private static async Task IncrementAttemptAsync(
        CloudDbContext db,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        await db.PairingSessions
            .Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.AttemptCount, s => s.AttemptCount + 1),
                cancellationToken);
}
