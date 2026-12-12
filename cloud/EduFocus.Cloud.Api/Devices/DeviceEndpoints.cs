using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Commands;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Api.Devices;

public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/devices");

        group.MapGet("/", ListDevicesAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapPost("/token/rotate", RotateTokenAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapDelete("/self", RevokeSelfAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Token);

        group.MapDelete("/{deviceId:guid}", RevokeDeviceAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> ListDevicesAsync(
        CloudDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var familyId = httpContext.User.FamilyId();
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        var devices = await db.Devices
            .AsNoTracking()
            .Where(d => d.FamilyId == familyId)
            .OrderBy(d => d.CreatedAtUtc)
            .Select(d => new DeviceDto(
                d.Id,
                d.Kind.ToString(),
                d.DisplayName,
                d.Platform,
                d.CreatedAtUtc,
                d.LastSeenAtUtc,
                d.RevokedAtUtc))
            .ToListAsync(cancellationToken);

        return Results.Ok(new DeviceListResponse(devices));
    }

    private static async Task<IResult> RotateTokenAsync(
        CloudDbContext db,
        PushStreamRegistry streams,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var deviceId = httpContext.User.DeviceId();
        var device = await db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        if (device is null)
        {
            return ApiResults.NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        var (token, hash) = DeviceTokenService.Create(device.Kind);
        var scopes = device.Kind == DeviceKind.Desktop
            ? DeviceScopes.Desktop
            : httpContext.User.Scopes();
        if (string.IsNullOrWhiteSpace(scopes))
        {
            scopes = device.Kind == DeviceKind.Desktop
                ? DeviceScopes.Desktop
                : DeviceScopes.Mobile;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.DeviceTokens
            .Where(t => t.DeviceId == deviceId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(t => t.RevokedAtUtc, now),
                cancellationToken);

        db.DeviceTokens.Add(new DeviceToken
        {
            Id = Guid.NewGuid(),
            DeviceId = deviceId,
            TokenHash = hash,
            Scopes = scopes,
            CreatedAtUtc = now,
        });
        db.CloudAuditLogs.Add(CloudAudit.Create(
            httpContext.User.FamilyId(),
            deviceId,
            "TokenRotated",
            now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        streams.Disconnect(deviceId);

        return Results.Ok(new RotateDeviceTokenResponse(token, now));
    }

    private static Task<IResult> RevokeSelfAsync(
        CloudDbContext db,
        PushStreamRegistry streams,
        CommandWaitRegistry commandWaits,
        VoucherRedeemAttemptLimiter voucherAttemptLimiter,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        RevokeDeviceAsync(
            httpContext.User.DeviceId(),
            db,
            streams,
            commandWaits,
            voucherAttemptLimiter,
            httpContext,
            cancellationToken);

    private static async Task<IResult> RevokeDeviceAsync(
        Guid deviceId,
        CloudDbContext db,
        PushStreamRegistry streams,
        CommandWaitRegistry commandWaits,
        VoucherRedeemAttemptLimiter voucherAttemptLimiter,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentDeviceId = httpContext.User.DeviceId();
        var familyId = httpContext.User.FamilyId();

        // Desktop tokens (including legacy rows that still carried family:admin)
        // may only revoke themselves; revoking another family device requires a
        // parent mobile device carrying family:admin (#173).
        if (deviceId != currentDeviceId
            && (httpContext.User.DeviceKind() != DeviceKind.Mobile
                || !httpContext.User.HasClaim(DeviceScopes.ClaimType, DeviceScopes.FamilyAdmin)))
        {
            return ApiResults.Forbidden("Chỉ ứng dụng phụ huynh mới có quyền thu hồi thiết bị khác trong gia đình.");
        }

        var target = await db.Devices
            .FirstOrDefaultAsync(
                d => d.Id == deviceId && d.FamilyId == familyId,
                cancellationToken);
        if (target is null)
        {
            return ApiResults.NotFound();
        }

        if (target.RevokedAtUtc is null)
        {
            var now = DateTimeOffset.UtcNow;
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            target.RevokedAtUtc = now;

            await db.DeviceTokens
                .Where(t => t.DeviceId == target.Id && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(t => t.RevokedAtUtc, now),
                    cancellationToken);
            await db.PushRegistrations
                .Where(p => p.DeviceId == target.Id && p.InvalidatedAtUtc == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(p => p.InvalidatedAtUtc, now),
                    cancellationToken);
            await db.PairingSessions
                .Where(s => s.DesktopDeviceId == target.Id && s.ClaimedAtUtc == null && s.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(s => s.ExpiresAtUtc, now),
                    cancellationToken);
            await db.Commands
                .Where(c => (c.DesktopDeviceId == target.Id || c.RequestedByDeviceId == target.Id)
                    && (c.Status == RemoteCommandStatus.Pending || c.Status == RemoteCommandStatus.Delivered))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(c => c.Status, RemoteCommandStatus.Cancelled)
                        .SetProperty(c => c.CompletedAtUtc, now)
                        .SetProperty(c => c.ResultCode, "device_revoked"),
                    cancellationToken);
            await db.DeviceSnapshotKeys
                .Where(k => k.DeviceId == target.Id)
                .ExecuteDeleteAsync(cancellationToken);
            await db.EncryptedSnapshots
                .Where(s => s.DesktopDeviceId == target.Id || s.RecipientDeviceId == target.Id)
                .ExecuteDeleteAsync(cancellationToken);

            db.CloudAuditLogs.Add(CloudAudit.Create(
                familyId,
                currentDeviceId,
                "DeviceRevoked",
                now,
                new { revokedDeviceId = target.Id }));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        streams.Disconnect(target.Id);
        commandWaits.RemoveDevice(target.Id);
        voucherAttemptLimiter.RemoveDevice(target.Id);
        return Results.Ok(new OperationResponse(true));
    }
}
