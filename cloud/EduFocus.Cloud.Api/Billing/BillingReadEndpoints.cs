using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Api.Billing;

public static class BillingReadEndpoints
{
    public static IEndpointRouteBuilder MapBillingReadEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/billing/plans", ListPlansAsync)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/billing/subscription", GetSubscriptionAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/license/lease", GetLicenseLeaseAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> ListPlansAsync(
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var plans = await db.SubscriptionPlans
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.SortOrder)
            .ToListAsync(cancellationToken);

        var dtos = plans
            .Select(p => new SubscriptionPlanDto(
                p.Code,
                p.DisplayNameVi,
                p.DisplayNameEn,
                p.BillingCycle,
                p.PriceVnd,
                p.Currency,
                p.MaxDesktopDevices,
                p.MaxMobileDevices,
                FamilyEntitlementEvaluator.ParseEntitlements(p.EntitlementsJson),
                p.IsInstitutional))
            .ToList();

        return Results.Ok(new SubscriptionPlansResponseDto(dtos, timeProvider.GetUtcNow()));
    }

    private static async Task<IResult> GetSubscriptionAsync(
        HttpContext httpContext,
        IFamilyEntitlementEvaluator evaluator,
        CancellationToken cancellationToken)
    {
        var familyId = httpContext.User.FamilyId();
        var status = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
        return status is null ? ApiResults.NotFound() : Results.Ok(status);
    }

    private static async Task<IResult> GetLicenseLeaseAsync(
        Guid? desktopDeviceId,
        HttpContext httpContext,
        CloudDbContext db,
        IFamilyEntitlementEvaluator evaluator,
        ILicenseLeaseSigner signer,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var familyId = httpContext.User.FamilyId();
        var callerDeviceId = httpContext.User.DeviceId();
        var callerKind = httpContext.User.DeviceKind();

        Guid targetDesktopId;
        if (callerKind == DeviceKind.Desktop)
        {
            if (desktopDeviceId is { } requested && requested != callerDeviceId)
            {
                return ApiResults.Forbidden("Thiết bị máy tính chỉ được lấy chứng chỉ bản quyền của chính nó.");
            }

            targetDesktopId = callerDeviceId;
        }
        else
        {
            Device? desktop;
            if (desktopDeviceId is { } requested && requested != Guid.Empty)
            {
                desktop = await db.Devices
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        d => d.Id == requested
                            && d.FamilyId == familyId
                            && d.Kind == DeviceKind.Desktop
                            && d.RevokedAtUtc == null,
                        cancellationToken);
            }
            else
            {
                desktop = await db.Devices
                    .AsNoTracking()
                    .Where(d => d.FamilyId == familyId
                        && d.Kind == DeviceKind.Desktop
                        && d.RevokedAtUtc == null)
                    .OrderByDescending(d => d.CreatedAtUtc)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (desktop is null)
            {
                return ApiResults.Error(
                    StatusCodes.Status404NotFound,
                    "desktop_not_found",
                    "Không tìm thấy thiết bị máy tính đang liên kết với gia đình.");
            }

            targetDesktopId = desktop.Id;
        }

        if (!signer.IsConfigured)
        {
            return ApiResults.Error(
                StatusCodes.Status503ServiceUnavailable,
                "license_signer_unconfigured",
                "Máy chủ chưa cấu hình khóa ký bản quyền ngoại tuyến Production.");
        }

        var status = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
        if (status is null)
        {
            return ApiResults.NotFound();
        }

        var lease = signer.IssueLease(status, targetDesktopId, timeProvider.GetUtcNow());
        return Results.Ok(lease);
    }
}
