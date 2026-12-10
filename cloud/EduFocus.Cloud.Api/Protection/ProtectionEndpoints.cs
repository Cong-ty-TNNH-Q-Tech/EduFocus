using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using ContractStateSource = EduFocus.Cloud.Contracts.Sync.ProtectionStateSource;
using EntityStateSource = EduFocus.Cloud.Data.Entities.ProtectionStateSource;

namespace EduFocus.Cloud.Api.Protection;

public static class ProtectionEndpoints
{
    public static IEndpointRouteBuilder MapProtectionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/protection/state", GetStateAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> GetStateAsync(
        Guid? deviceId,
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ thiết bị phụ huynh mới được xem trạng thái bảo vệ.");
        }

        if (deviceId == Guid.Empty)
        {
            return ApiResults.InvalidRequest("Mã thiết bị không hợp lệ.");
        }

        var familyId = httpContext.User.FamilyId();
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        Device? desktop;
        DeviceProtectionState? state;

        if (deviceId.HasValue)
        {
            desktop = await db.Devices
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    d => d.Id == deviceId.Value
                        && d.FamilyId == familyId
                        && d.Kind == DeviceKind.Desktop
                        && d.RevokedAtUtc == null,
                    cancellationToken);
            if (desktop is null)
            {
                return ApiResults.NotFound();
            }

            state = await db.DeviceProtectionStates
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    s => s.FamilyId == familyId && s.DeviceId == desktop.Id,
                    cancellationToken);
        }
        else
        {
            var desktops = await db.Devices
                .AsNoTracking()
                .Where(d => d.FamilyId == familyId
                    && d.Kind == DeviceKind.Desktop
                    && d.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);
            if (desktops.Count == 0)
            {
                return ApiResults.NotFound();
            }

            var states = await db.DeviceProtectionStates
                .AsNoTracking()
                .Where(s => s.FamilyId == familyId)
                .ToDictionaryAsync(s => s.DeviceId, cancellationToken);

            desktop = desktops
                .OrderByDescending(d => states.TryGetValue(d.Id, out var s)
                    ? s.ChangedAtUtc
                    : DateTimeOffset.MinValue)
                .ThenByDescending(d => d.LastSeenAtUtc ?? d.CreatedAtUtc)
                .First();
            states.TryGetValue(desktop.Id, out state);
        }

        var now = timeProvider.GetUtcNow();
        return Results.Ok(new ProtectionStateDto(
            desktop.Id,
            desktop.DisplayName,
            state is not null,
            state?.Enabled,
            state is not null ? MapSource(state.Source) : null,
            state?.ScheduleOverrideUntilUtc,
            state?.ChangedAtUtc,
            state?.UpdatedAtUtc,
            desktop.LastSeenAtUtc,
            now));
    }

    private static ContractStateSource MapSource(EntityStateSource source) => source switch
    {
        EntityStateSource.Manual => ContractStateSource.Manual,
        EntityStateSource.Schedule => ContractStateSource.Schedule,
        EntityStateSource.Remote => ContractStateSource.Remote,
        _ => ContractStateSource.None,
    };
}
