using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Api.Snapshots;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using ContractCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;
using ContractCommandOutcome = EduFocus.Cloud.Contracts.Commands.RemoteCommandOutcome;
using ContractCommandStatus = EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus;
using ContractSnapshotMode = EduFocus.Cloud.Contracts.Snapshots.SnapshotCaptureMode;
using EntityCommandKind = EduFocus.Cloud.Data.Entities.RemoteCommandKind;
using EntityCommandStatus = EduFocus.Cloud.Data.Entities.RemoteCommandStatus;
using EntitySnapshotMode = EduFocus.Cloud.Data.Entities.SnapshotMode;

namespace EduFocus.Cloud.Api.Commands;

public static class CommandEndpoints
{
    public const int CommandTtlMinutes = 5;
    public const int SnapshotCommandTtlSeconds = 60;
    public const int MaxWaitSeconds = 25;
    public const int MaxResultCodeLength = 64;
    public const int MaxResultMessageLength = 256;
    public static readonly TimeSpan RedeliveryCooldown = TimeSpan.FromSeconds(15);

    public static IEndpointRouteBuilder MapCommandEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/commands");

        group.MapPost("/", CreateCommandAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapGet("/pending", GetPendingAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapPost("/{commandId:guid}/result", ReportResultAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapGet("/{commandId:guid}", GetCommandAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> CreateCommandAsync(
        HttpContext httpContext,
        CloudDbContext db,
        CommandCreateRateLimiter commandRateLimiter,
        SnapshotRateLimiter snapshotRateLimiter,
        IFamilyEntitlementEvaluator entitlementEvaluator,
        CommandWaitRegistry waitRegistry,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ thiết bị phụ huynh mới được gửi lệnh điều khiển từ xa.");
        }

        if (commandRateLimiter.TryAcquireOrReject(httpContext) is { } rejected)
        {
            return rejected;
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        CreateCommandRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<CreateCommandRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null
            || !Enum.IsDefined(request.Kind)
            || request.TargetDeviceId == Guid.Empty
            || (request.SnapshotMode is { } requestedMode && !Enum.IsDefined(requestedMode)))
        {
            return ApiResults.InvalidRequest("Lệnh điều khiển không hợp lệ.");
        }

        var familyId = httpContext.User.FamilyId();
        var mobileDeviceId = httpContext.User.DeviceId();

        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        var desktop = await db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(
                d => d.Id == request.TargetDeviceId
                    && d.FamilyId == familyId
                    && d.Kind == DeviceKind.Desktop
                    && d.RevokedAtUtc == null,
                cancellationToken);
        if (desktop is null)
        {
            return ApiResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var isSnapshot = request.Kind == ContractCommandKind.CaptureSnapshot;
        var snapshotReserved = false;
        if (isSnapshot)
        {
            var subscription = await entitlementEvaluator.EvaluateFamilyAsync(familyId, cancellationToken);
            if (subscription is null
                || !subscription.Entitlements.Contains(EntitlementCodes.LiveSnapshot, StringComparer.Ordinal))
            {
                return ApiResults.Error(
                    StatusCodes.Status402PaymentRequired,
                    "upgrade_required_live_snapshot",
                    "Tính năng Xem nhanh hiện tại yêu cầu kích hoạt Gói Gia đình hoặc Gói Tập thể Nhà trường có hỗ trợ Xem nhanh.");
            }

            if (snapshotRateLimiter.TryAcquireOrReject(httpContext, familyId, subscription.PlanCode, now) is { } snapRejected)
            {
                return snapRejected;
            }

            snapshotReserved = true;
        }

        RemoteCommand command;
        var committed = false;

        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);
        try
        {
            var active = await db.Commands
                .Where(c => c.DesktopDeviceId == desktop.Id
                    && (isSnapshot
                        ? c.Kind == EntityCommandKind.CaptureSnapshot
                        : c.Kind != EntityCommandKind.CaptureSnapshot)
                    && (c.Status == EntityCommandStatus.Pending
                        || c.Status == EntityCommandStatus.Delivered))
                .ToListAsync(cancellationToken);

            List<Guid>? terminatedSnapshotIds = null;
            foreach (var existing in active)
            {
                if (existing.ExpiresAtUtc <= now)
                {
                    MarkExpired(db, existing, now);
                    if (existing.Kind == EntityCommandKind.CaptureSnapshot)
                    {
                        (terminatedSnapshotIds ??= []).Add(existing.Id);
                    }
                }
                else if (existing.Status == EntityCommandStatus.Delivered || !request.ReplacePending)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    if (snapshotReserved)
                    {
                        snapshotRateLimiter.ReleaseReservation(familyId, now);
                    }

                    return CommandPendingConflict();
                }
                else
                {
                    existing.Status = EntityCommandStatus.Cancelled;
                    existing.CompletedAtUtc = now;
                    existing.ResultCode = "superseded";
                    if (existing.Kind == EntityCommandKind.CaptureSnapshot)
                    {
                        (terminatedSnapshotIds ??= []).Add(existing.Id);
                    }

                    db.CloudAuditLogs.Add(CloudAudit.Create(
                        familyId,
                        mobileDeviceId,
                        "CommandExpired",
                        now,
                        new
                        {
                            commandId = existing.Id,
                            desktopDeviceId = desktop.Id,
                            kind = WireName(existing.Kind),
                            reason = "superseded",
                        }));
                }
            }

            if (terminatedSnapshotIds is { Count: > 0 })
            {
                await db.EncryptedSnapshots
                    .Where(s => terminatedSnapshotIds.Contains(s.CommandId))
                    .ExecuteDeleteAsync(cancellationToken);
            }

            if (active.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            command = new RemoteCommand
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                DesktopDeviceId = desktop.Id,
                RequestedByDeviceId = mobileDeviceId,
                Kind = MapKind(request.Kind),
                SnapshotMode = isSnapshot
                    ? MapSnapshotMode(request.SnapshotMode ?? ContractSnapshotMode.Both)
                    : null,
                Status = EntityCommandStatus.Pending,
                CreatedAtUtc = now,
                ExpiresAtUtc = isSnapshot
                    ? now.AddSeconds(SnapshotCommandTtlSeconds)
                    : now.AddMinutes(CommandTtlMinutes),
            };
            db.Commands.Add(command);
            db.CloudAuditLogs.Add(CloudAudit.Create(
                familyId,
                mobileDeviceId,
                "CommandCreated",
                now,
                new
                {
                    commandId = command.Id,
                    desktopDeviceId = desktop.Id,
                    kind = WireName(command.Kind),
                    expiresAtUtc = command.ExpiresAtUtc,
                }));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (snapshotReserved)
            {
                snapshotRateLimiter.ReleaseReservation(familyId, now);
            }

            return CommandPendingConflict();
        }
        finally
        {
            if (!committed && snapshotReserved)
            {
                snapshotRateLimiter.ReleaseReservation(familyId, now);
            }
        }

        waitRegistry.Notify(desktop.Id);
        return Results.Created($"/v1/commands/{command.Id}", ToDto(command, now));
    }

    private static async Task<IResult> GetPendingAsync(
        int? wait,
        string? kind,
        HttpContext httpContext,
        CloudDbContext db,
        CommandWaitRegistry waitRegistry,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Desktop)
        {
            return ApiResults.Forbidden("Chỉ máy tính đã ghép nối mới được nhận lệnh điều khiển.");
        }

        var waitSeconds = wait ?? 0;
        if (waitSeconds is < 0 or > MaxWaitSeconds)
        {
            return ApiResults.InvalidRequest($"Tham số wait phải nằm trong khoảng 0–{MaxWaitSeconds} giây.");
        }

        var normalizedFilter = string.IsNullOrWhiteSpace(kind)
            ? "all"
            : kind.Trim().ToLowerInvariant();
        if (normalizedFilter is not ("all" or "protection" or "snapshot"))
        {
            return ApiResults.InvalidRequest("Tham số kind chỉ chấp nhận all, protection hoặc snapshot.");
        }

        var familyId = httpContext.User.FamilyId();
        var desktopDeviceId = httpContext.User.DeviceId();

        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        using var waitSubscription = waitSeconds > 0
            ? waitRegistry.Subscribe(desktopDeviceId)
            : null;

        var (delivered, retryAfter) = await TryDeliverNextAsync(
            db, familyId, desktopDeviceId, normalizedFilter, timeProvider.GetUtcNow(), cancellationToken);
        if (delivered is not null)
        {
            return Results.Ok(delivered);
        }

        if (waitSubscription is not null)
        {
            var requestedWait = TimeSpan.FromSeconds(waitSeconds);
            var effectiveWait = retryAfter is { } cooldown && cooldown < requestedWait
                ? cooldown
                : requestedWait;

            var signaled = await waitSubscription.WaitAsync(effectiveWait, cancellationToken);
            if (signaled || retryAfter is { } lease && lease <= requestedWait)
            {
                db.ChangeTracker.Clear();
                (delivered, _) = await TryDeliverNextAsync(
                    db, familyId, desktopDeviceId, normalizedFilter, timeProvider.GetUtcNow(), cancellationToken);
                if (delivered is not null)
                {
                    return Results.Ok(delivered);
                }
            }
        }

        return Results.NoContent();
    }

    private static async Task<(CommandDto? Delivered, TimeSpan? RetryAfter)> TryDeliverNextAsync(
        CloudDbContext db,
        Guid familyId,
        Guid desktopDeviceId,
        string kindFilter,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);

        var active = await db.Commands
            .Where(c => c.FamilyId == familyId
                && c.DesktopDeviceId == desktopDeviceId
                && (c.Status == EntityCommandStatus.Pending
                    || c.Status == EntityCommandStatus.Delivered))
            .OrderBy(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        if (active.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return (null, null);
        }

        RemoteCommand? chosen = null;
        var mutated = false;
        List<Guid>? expiredSnapshotIds = null;

        foreach (var candidate in active)
        {
            if (IsCommandOverdue(candidate, now))
            {
                MarkExpired(db, candidate, now);
                if (candidate.Kind == EntityCommandKind.CaptureSnapshot)
                {
                    (expiredSnapshotIds ??= []).Add(candidate.Id);
                }

                mutated = true;
                continue;
            }

            var matchesFilter = kindFilter switch
            {
                "protection" => candidate.Kind != EntityCommandKind.CaptureSnapshot,
                "snapshot" => candidate.Kind == EntityCommandKind.CaptureSnapshot,
                _ => true,
            };
            if (!matchesFilter)
            {
                continue;
            }

            chosen ??= candidate;
        }

        TimeSpan? retryAfter = null;
        if (chosen is not null)
        {
            if (chosen.Status == EntityCommandStatus.Pending)
            {
                chosen.Status = EntityCommandStatus.Delivered;
                chosen.DeliveredAtUtc = now;
                db.CloudAuditLogs.Add(CloudAudit.Create(
                    familyId,
                    desktopDeviceId,
                    "CommandDelivered",
                    now,
                    new
                    {
                        commandId = chosen.Id,
                        desktopDeviceId,
                        kind = WireName(chosen.Kind),
                    }));
                mutated = true;
            }
            else if (chosen.Status == EntityCommandStatus.Delivered)
            {
                var nextRedeliveryAt = (chosen.DeliveredAtUtc ?? chosen.CreatedAtUtc) + RedeliveryCooldown;
                if (now < nextRedeliveryAt)
                {
                    retryAfter = nextRedeliveryAt - now;
                    chosen = null;
                }
                else
                {
                    chosen.DeliveredAtUtc = now;
                    mutated = true;
                }
            }
        }

        if (expiredSnapshotIds is { Count: > 0 })
        {
            await db.EncryptedSnapshots
                .Where(s => expiredSnapshotIds.Contains(s.CommandId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (mutated)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return (chosen is null ? null : ToDto(chosen, now), retryAfter);
    }

    private static async Task<IResult> ReportResultAsync(
        Guid commandId,
        HttpContext httpContext,
        CloudDbContext db,
        PushStreamRegistry pushStreams,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Desktop)
        {
            return ApiResults.Forbidden("Chỉ máy tính đã ghép nối mới được báo cáo kết quả lệnh.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        ReportCommandResultRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<ReportCommandResultRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null || !Enum.IsDefined(request.Status))
        {
            return ApiResults.InvalidRequest("Kết quả lệnh không hợp lệ.");
        }

        var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();
        if (code is not null && (code.Length > MaxResultCodeLength || code.Any(char.IsControl)))
        {
            return ApiResults.InvalidRequest("Mã kết quả lệnh không hợp lệ.");
        }

        var message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim();
        if (message is not null && (message.Length > MaxResultMessageLength || message.Any(char.IsControl)))
        {
            return ApiResults.InvalidRequest("Thông báo kết quả lệnh không hợp lệ.");
        }

        var familyId = httpContext.User.FamilyId();
        var desktopDeviceId = httpContext.User.DeviceId();
        var now = timeProvider.GetUtcNow();

        var command = await db.Commands
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == commandId
                    && c.FamilyId == familyId
                    && c.DesktopDeviceId == desktopDeviceId,
                cancellationToken);
        if (command is null)
        {
            return ApiResults.NotFound();
        }

        if (IsTerminal(command.Status))
        {
            return Results.Ok(ToDto(command, now));
        }

        var targetStatus = request.Status switch
        {
            ContractCommandOutcome.Succeeded => EntityCommandStatus.Succeeded,
            ContractCommandOutcome.Failed => EntityCommandStatus.Failed,
            _ => EntityCommandStatus.Expired,
        };
        var finalCode = code ?? DefaultCode(request.Status);

        await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);
        var updated = await db.Commands
            .Where(c => c.Id == commandId
                && c.FamilyId == familyId
                && c.DesktopDeviceId == desktopDeviceId
                && (c.Status == EntityCommandStatus.Pending || c.Status == EntityCommandStatus.Delivered))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.Status, targetStatus)
                    .SetProperty(c => c.DeliveredAtUtc, c => c.DeliveredAtUtc ?? now)
                    .SetProperty(c => c.CompletedAtUtc, now)
                    .SetProperty(c => c.ResultCode, finalCode)
                    .SetProperty(c => c.ResultMessage, message),
                cancellationToken);

        if (updated == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            var latest = await db.Commands
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.Id == commandId
                        && c.FamilyId == familyId
                        && c.DesktopDeviceId == desktopDeviceId,
                    cancellationToken);
            return latest is null ? ApiResults.NotFound() : Results.Ok(ToDto(latest, now));
        }

        if (command.Kind == EntityCommandKind.CaptureSnapshot
            && targetStatus != EntityCommandStatus.Succeeded)
        {
            await db.EncryptedSnapshots
                .Where(s => s.CommandId == commandId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        var auditAction = request.Status == ContractCommandOutcome.Expired
            ? "CommandExpired"
            : "CommandCompleted";
        db.CloudAuditLogs.Add(CloudAudit.Create(
            familyId,
            desktopDeviceId,
            auditAction,
            now,
            new
            {
                commandId = command.Id,
                desktopDeviceId,
                kind = WireName(command.Kind),
                status = WireStatus(targetStatus),
                code = finalCode,
            }));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var completedCommand = await db.Commands
            .AsNoTracking()
            .FirstAsync(c => c.Id == commandId, cancellationToken);

        _ = await pushStreams.SendAsync(
            familyId,
            new Dictionary<string, string>
            {
                ["type"] = "command_completed",
                ["commandId"] = command.Id.ToString("D"),
                ["kind"] = WireName(command.Kind),
                ["status"] = WireStatus(targetStatus),
            },
            CancellationToken.None);

        return Results.Ok(ToDto(completedCommand, now));
    }

    private static async Task<IResult> GetCommandAsync(
        Guid commandId,
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ thiết bị phụ huynh mới được xem trạng thái lệnh.");
        }

        var familyId = httpContext.User.FamilyId();
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        var command = await db.Commands
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == commandId && c.FamilyId == familyId,
                cancellationToken);
        if (command is null)
        {
            return ApiResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        if (!IsTerminal(command.Status) && IsCommandOverdue(command, now))
        {
            if (await TryExpireCommandAtomicallyAsync(db, command, now, cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            command = await db.Commands
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.Id == commandId && c.FamilyId == familyId,
                    cancellationToken);
            if (command is null)
            {
                return ApiResults.NotFound();
            }
        }

        return Results.Ok(ToDto(command, now));
    }

    public static readonly TimeSpan SnapshotPayloadResultGrace = TimeSpan.FromSeconds(15);

    public static bool IsCommandOverdue(RemoteCommand command, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ExpiresAtUtc > now)
            return false;

        // Keep command.ExpiresAtUtc immutable (bound into AES-256-GCM AAD), while granting a short
        // 15s grace window once PUT /v1/snapshots/{id}/blob has set PayloadReadyAtUtc so Desktop's
        // immediate follow-up POST /v1/commands/{id}/result never races a concurrent poll (#233).
        if (command.Kind == EntityCommandKind.CaptureSnapshot
            && command.PayloadReadyAtUtc is { } payloadReadyAt
            && now < payloadReadyAt + SnapshotPayloadResultGrace)
        {
            return false;
        }

        return true;
    }

    public static async Task<bool> TryExpireCommandAtomicallyAsync(
        CloudDbContext db,
        RemoteCommand command,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!IsCommandOverdue(command, now))
            return false;

        var graceCutoff = now - SnapshotPayloadResultGrace;
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.BeginImmediateTransactionAsync(cancellationToken)
            : null;

        var updated = await db.Commands
            .Where(c => c.Id == command.Id
                && (c.Status == EntityCommandStatus.Pending || c.Status == EntityCommandStatus.Delivered)
                && c.ExpiresAtUtc <= now
                && (c.Kind != EntityCommandKind.CaptureSnapshot
                    || c.PayloadReadyAtUtc == null
                    || c.PayloadReadyAtUtc <= graceCutoff))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.Status, EntityCommandStatus.Expired)
                    .SetProperty(c => c.CompletedAtUtc, now)
                    .SetProperty(c => c.ResultCode, c => c.ResultCode ?? "expired"),
                cancellationToken);

        if (updated == 0)
        {
            return false;
        }

        if (command.Kind == EntityCommandKind.CaptureSnapshot)
        {
            await db.EncryptedSnapshots
                .Where(s => s.CommandId == command.Id)
                .ExecuteDeleteAsync(cancellationToken);
        }

        db.CloudAuditLogs.Add(CloudAudit.Create(
            command.FamilyId,
            null,
            "CommandExpired",
            now,
            new
            {
                commandId = command.Id,
                desktopDeviceId = command.DesktopDeviceId,
                kind = WireName(command.Kind),
            }));

        if (transaction is not null)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return true;
    }

    internal static void MarkExpired(CloudDbContext db, RemoteCommand command, DateTimeOffset now)
    {
        command.Status = EntityCommandStatus.Expired;
        command.CompletedAtUtc = now;
        command.ResultCode ??= "expired";
        db.CloudAuditLogs.Add(CloudAudit.Create(
            command.FamilyId,
            null,
            "CommandExpired",
            now,
            new
            {
                commandId = command.Id,
                desktopDeviceId = command.DesktopDeviceId,
                kind = WireName(command.Kind),
            }));
    }

    private static bool IsTerminal(EntityCommandStatus status) =>
        status is EntityCommandStatus.Succeeded
            or EntityCommandStatus.Failed
            or EntityCommandStatus.Expired
            or EntityCommandStatus.Cancelled;

    private static IResult CommandPendingConflict() =>
        ApiResults.Error(
            StatusCodes.Status409Conflict,
            "command_pending",
            "Đang có lệnh chờ trên máy tính.");

    private static EntityCommandKind MapKind(ContractCommandKind kind) => kind switch
    {
        ContractCommandKind.EnableProtection => EntityCommandKind.EnableProtection,
        ContractCommandKind.CaptureSnapshot => EntityCommandKind.CaptureSnapshot,
        _ => EntityCommandKind.DisableProtection,
    };

    private static ContractCommandKind MapKind(EntityCommandKind kind) => kind switch
    {
        EntityCommandKind.EnableProtection => ContractCommandKind.EnableProtection,
        EntityCommandKind.CaptureSnapshot => ContractCommandKind.CaptureSnapshot,
        _ => ContractCommandKind.DisableProtection,
    };

    private static EntitySnapshotMode MapSnapshotMode(ContractSnapshotMode mode) => mode switch
    {
        ContractSnapshotMode.Screen => EntitySnapshotMode.Screen,
        ContractSnapshotMode.Webcam => EntitySnapshotMode.Webcam,
        _ => EntitySnapshotMode.Both,
    };

    private static ContractSnapshotMode? MapSnapshotMode(EntitySnapshotMode? mode) => mode switch
    {
        EntitySnapshotMode.Screen => ContractSnapshotMode.Screen,
        EntitySnapshotMode.Webcam => ContractSnapshotMode.Webcam,
        EntitySnapshotMode.Both => ContractSnapshotMode.Both,
        _ => null,
    };

    private static ContractCommandStatus MapStatus(EntityCommandStatus status) => status switch
    {
        EntityCommandStatus.Pending => ContractCommandStatus.Pending,
        EntityCommandStatus.Delivered => ContractCommandStatus.Delivered,
        EntityCommandStatus.Succeeded => ContractCommandStatus.Succeeded,
        EntityCommandStatus.Failed => ContractCommandStatus.Failed,
        EntityCommandStatus.Expired => ContractCommandStatus.Expired,
        _ => ContractCommandStatus.Cancelled,
    };

    private static string DefaultCode(ContractCommandOutcome outcome) => outcome switch
    {
        ContractCommandOutcome.Succeeded => "ok",
        ContractCommandOutcome.Expired => "expired",
        _ => "failed",
    };

    private static string WireName(EntityCommandKind kind) => kind switch
    {
        EntityCommandKind.EnableProtection => "enable_protection",
        EntityCommandKind.CaptureSnapshot => "capture_snapshot",
        _ => "disable_protection",
    };

    private static string WireStatus(EntityCommandStatus status) => status switch
    {
        EntityCommandStatus.Pending => "pending",
        EntityCommandStatus.Delivered => "delivered",
        EntityCommandStatus.Succeeded => "succeeded",
        EntityCommandStatus.Failed => "failed",
        EntityCommandStatus.Expired => "expired",
        _ => "cancelled",
    };

    private static CommandDto ToDto(RemoteCommand command, DateTimeOffset serverTimeUtc) =>
        new(
            command.Id,
            command.DesktopDeviceId,
            command.RequestedByDeviceId,
            MapKind(command.Kind),
            MapStatus(command.Status),
            command.CreatedAtUtc,
            command.ExpiresAtUtc,
            command.DeliveredAtUtc,
            command.CompletedAtUtc,
            command.ResultCode,
            command.ResultMessage,
            serverTimeUtc,
            MapSnapshotMode(command.SnapshotMode),
            command.PayloadReadyAtUtc);
}
