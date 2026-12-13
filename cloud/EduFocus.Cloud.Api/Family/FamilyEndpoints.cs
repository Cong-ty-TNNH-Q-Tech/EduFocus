using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Commands;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Api.Snapshots;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Family;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Api.Families;

public static class FamilyEndpoints
{
    public const string ConfirmationText = "XÓA";

    public static IEndpointRouteBuilder MapFamilyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapDelete("/family", DeleteAsync)
            .RequireAuthorization(AuthorizationPolicies.FamilyAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> DeleteAsync(
        HttpContext httpContext,
        CloudDbContext db,
        PushStreamRegistry streams,
        CommandWaitRegistry commandWaits,
        SnapshotRateLimiter snapshotRateLimiter,
        VoucherRedeemAttemptLimiter voucherAttemptLimiter,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ thiết bị phụ huynh mới có quyền xóa dữ liệu gia đình.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        DeleteFamilyRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<DeleteFamilyRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request?.Confirmation != ConfirmationText)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "confirmation_required",
                $"Nhập đúng chữ {ConfirmationText} để xác nhận xóa toàn bộ dữ liệu cloud.");
        }

        var familyId = httpContext.User.FamilyId();
        var now = DateTimeOffset.UtcNow;

        await SchoolSeatReleaseHelper.SeatMutationGate.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);
            var familyDevices = await db.Devices
                .AsNoTracking()
                .Where(d => d.FamilyId == familyId)
                .Select(d => new { d.Id, d.Kind })
                .ToListAsync(cancellationToken);
            var desktopDeviceIds = familyDevices.Where(d => d.Kind == DeviceKind.Desktop).Select(d => d.Id).ToList();
            var mobileDeviceIds = familyDevices.Where(d => d.Kind == DeviceKind.Mobile).Select(d => d.Id).ToList();

            await SchoolSeatReleaseHelper.ReleaseForFamilyAsync(
                db,
                familyId,
                now,
                cancellationToken: cancellationToken);

            var deleted = await db.Families
                .Where(f => f.Id == familyId)
                .ExecuteDeleteAsync(cancellationToken);
            if (deleted == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.NotFound();
            }

            // The family is gone; keep an anonymous audit trail without family or device identifiers.
            db.CloudAuditLogs.Add(CloudAudit.Create(null, null, "FamilyDeleted", now));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            streams.DisconnectFamily(familyId);
            snapshotRateLimiter.RemoveFamily(familyId);
            voucherAttemptLimiter.RemoveDevices(mobileDeviceIds);
            foreach (var desktopId in desktopDeviceIds)
            {
                commandWaits.RemoveDevice(desktopId);
            }

            return Results.Ok(new OperationResponse(true));
        }
        finally
        {
            SchoolSeatReleaseHelper.SeatMutationGate.Release();
        }
    }
}
