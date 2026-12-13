using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public static class BillingCheckoutEndpoints
{
    public const int MaxWebhookBodyBytes = 64 * 1024;
    public static readonly TimeSpan CheckoutExpiry = TimeSpan.FromMinutes(15);
    private static SemaphoreSlim ActivationWriteGate => SchoolSeatReleaseHelper.SeatMutationGate;

    public static IEndpointRouteBuilder MapBillingCheckoutEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/billing/checkout", CreateCheckoutAsync)
            .RequireAuthorization(AuthorizationPolicies.FamilyAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapPost("/billing/webhooks/{provider}", HandleWebhookAsync)
            .RequireRateLimiting(RateLimitPolicies.Webhook);

        endpoints.MapPost("/billing/google-play/verify", VerifyGooglePlayAsync)
            .RequireAuthorization(AuthorizationPolicies.FamilyAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapPost("/billing/sandbox/complete", CompleteSandboxCheckoutAsync)
            .RequireAuthorization(AuthorizationPolicies.FamilyAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> CreateCheckoutAsync(
        HttpContext httpContext,
        CloudDbContext db,
        IBillingGateway gateway,
        IOrderCodeGenerator orderCodeGenerator,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ ứng dụng điện thoại phụ huynh mới được tạo giao dịch thuê bao.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        CreateCheckoutRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<CreateCheckoutRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        var planCode = request?.PlanCode?.Trim();
        if (string.IsNullOrWhiteSpace(planCode))
        {
            return ApiResults.InvalidRequest("Vui lòng chọn mã gói thuê bao.");
        }

        var plan = await db.SubscriptionPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Code == planCode && p.IsActive && !p.IsInstitutional && p.PriceVnd > 0,
                cancellationToken);
        if (plan is null)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_plan",
                "Gói thuê bao cá nhân không tồn tại hoặc không khả dụng.");
        }

        var familyId = httpContext.User.FamilyId();
        var deviceId = httpContext.User.DeviceId();
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.Add(CheckoutExpiry);

        long orderCode = 0;
        PaymentTransaction? transaction = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            orderCode = orderCodeGenerator.Next(now);
            var draft = gateway.BuildCheckout(orderCode, plan, expiresAt);
            transaction = new PaymentTransaction
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                Provider = draft.Provider,
                OrderCode = orderCode,
                PlanCode = plan.Code,
                AmountVnd = plan.PriceVnd,
                Currency = plan.Currency,
                Status = PaymentTransactionStatus.Pending,
                CreatedAtUtc = now,
                ExpiresAtUtc = expiresAt,
            };
            var auditLog = CloudAudit.Create(
                familyId,
                deviceId,
                "BillingCheckoutCreated",
                now,
                new { orderCode, planCode = plan.Code, amountVnd = plan.PriceVnd });

            db.PaymentTransactions.Add(transaction);
            db.CloudAuditLogs.Add(auditLog);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(new CheckoutSessionDto(
                    transaction.Id,
                    orderCode,
                    plan.Code,
                    plan.PriceVnd,
                    plan.Currency,
                    draft.QrPayload,
                    draft.CheckoutUrl,
                    draft.BankBin,
                    draft.AccountNumber,
                    draft.AccountName,
                    draft.TransferContent,
                    expiresAt,
                    draft.IsSandbox));
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                db.Entry(transaction).State = EntityState.Detached;
                db.Entry(auditLog).State = EntityState.Detached;
            }
        }

        return ApiResults.Error(
            StatusCodes.Status503ServiceUnavailable,
            "checkout_unavailable",
            "Không thể khởi tạo đơn thanh toán lúc này. Vui lòng thử lại.");
    }

    private static async Task<IResult> HandleWebhookAsync(
        string provider,
        HttpContext httpContext,
        CloudDbContext db,
        IBillingGateway gateway,
        IFamilyEntitlementEvaluator evaluator,
        PushStreamRegistry pushStreams,
        IOptions<BillingOptions> billingOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!TryMapWebhookProvider(provider, out var providerKind))
        {
            return ApiResults.NotFound("Cổng thanh toán không được hỗ trợ.");
        }

        if (providerKind == PaymentProviderKind.Sandbox && !gateway.IsSandbox)
        {
            return ApiResults.Error(
                StatusCodes.Status403Forbidden,
                "sandbox_disabled",
                "Webhook sandbox không khả dụng khi cổng thanh toán thực tế đang hoạt động.");
        }

        if (httpContext.Request.ContentLength > MaxWebhookBodyBytes)
        {
            return ApiResults.Error(
                StatusCodes.Status413PayloadTooLarge,
                "payload_too_large",
                "Payload webhook vượt quá giới hạn 64 KB.");
        }

        byte[] rawBody;
        using (var ms = new MemoryStream())
        {
            await httpContext.Request.Body.CopyToAsync(ms, cancellationToken);
            if (ms.Length == 0 || ms.Length > MaxWebhookBodyBytes)
            {
                return ApiResults.InvalidRequest("Payload webhook trống hoặc vượt giới hạn.");
            }

            rawBody = ms.ToArray();
        }

        var now = timeProvider.GetUtcNow();
        var signature = httpContext.Request.Headers["X-PayOS-Signature"].FirstOrDefault()
            ?? httpContext.Request.Headers["X-Webhook-Signature"].FirstOrDefault();

        if (!gateway.VerifyWebhookSignature(rawBody, signature))
        {
            httpContext.Items[PreAuthGuardMiddleware.AuthFailedItemKey] = true;
            db.CloudAuditLogs.Add(CloudAudit.Create(
                null,
                null,
                "BillingWebhookInvalidSignature",
                now,
                new { provider }));
            await db.SaveChangesAsync(cancellationToken);

            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "invalid_webhook_signature",
                "Chữ ký HMAC của webhook không hợp lệ.");
        }

        PayOsWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<PayOsWebhookPayload>(rawBody, ApiJson.Options);
        }
        catch (JsonException)
        {
            return ApiResults.InvalidRequest("Body webhook không đúng định dạng JSON.");
        }

        if (payload is null
            || payload.OrderCode <= 0
            || string.IsNullOrWhiteSpace(payload.ProviderTransactionId)
            || payload.ProviderTransactionId.Length > 128
            || string.IsNullOrWhiteSpace(payload.Status))
        {
            return ApiResults.InvalidRequest("Thông tin giao dịch trong webhook không hợp lệ.");
        }

        var normalizedStatus = payload.Status.Trim().ToUpperInvariant();
        var rawHash = Convert.ToHexStringLower(SHA256.HashData(rawBody));

        if (normalizedStatus is "CANCELLED" or "CANCELED" or "FAILED" or "EXPIRED")
        {
            return await HandleNonPaidWebhookStatusAsync(
                db,
                evaluator,
                providerKind,
                payload.OrderCode,
                normalizedStatus,
                markFailed: true,
                rawHash,
                now,
                cancellationToken);
        }

        if (normalizedStatus is "PENDING" or "PROCESSING")
        {
            return await HandleNonPaidWebhookStatusAsync(
                db,
                evaluator,
                providerKind,
                payload.OrderCode,
                normalizedStatus,
                markFailed: false,
                rawHash,
                now,
                cancellationToken);
        }

        if (normalizedStatus != "PAID")
        {
            return ApiResults.InvalidRequest("Trạng thái giao dịch trong webhook không hợp lệ.");
        }

        return await CompleteOrderAtomicallyAsync(
            db,
            evaluator,
            pushStreams,
            billingOptions.Value,
            providerKind,
            payload.OrderCode,
            payload.ProviderTransactionId.Trim(),
            payload.AmountVnd,
            payload.PaidAtUtc ?? now,
            now,
            rawHash,
            expectedFamilyId: null,
            cancellationToken);
    }

    private static async Task<IResult> VerifyGooglePlayAsync(
        HttpContext httpContext,
        CloudDbContext db,
        GooglePlayBillingVerifier verifier,
        IOrderCodeGenerator orderCodeGenerator,
        IFamilyEntitlementEvaluator evaluator,
        PushStreamRegistry pushStreams,
        IOptions<BillingOptions> billingOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ ứng dụng điện thoại phụ huynh mới được xác thực giao dịch thuê bao.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        GooglePlayVerifyRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<GooglePlayVerifyRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null)
        {
            return ApiResults.InvalidRequest("Thiếu thông tin xác thực Google Play.");
        }

        var familyId = httpContext.User.FamilyId();
        var deviceId = httpContext.User.DeviceId();
        var now = timeProvider.GetUtcNow();

        if (!verifier.VerifyPurchase(familyId, request, out var errorCode))
        {
            db.CloudAuditLogs.Add(CloudAudit.Create(
                familyId,
                deviceId,
                "GooglePlayVerifyRejected",
                now,
                new { reason = errorCode }));
            await db.SaveChangesAsync(cancellationToken);

            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                errorCode ?? "invalid_purchase_signature",
                "Không xác thực được giao dịch Google Play.");
        }

        var plan = await db.SubscriptionPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Code == request.PlanCode.Trim() && p.IsActive && !p.IsInstitutional,
                cancellationToken);
        if (plan is null)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_plan",
                "Mã gói Google Play không hợp lệ.");
        }

        await ActivationWriteGate.WaitAsync(cancellationToken);
        try
        {
            var normalizedOrderId = request.OrderId.Trim();
            var existingTx = await db.PaymentTransactions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    t => t.Provider == PaymentProviderKind.GooglePlay
                        && t.ProviderTransactionId == normalizedOrderId,
                    cancellationToken);

            if (existingTx is not null)
            {
                if (existingTx.FamilyId != familyId)
                {
                    return ApiResults.Error(
                        StatusCodes.Status409Conflict,
                        "transaction_already_claimed",
                        "Giao dịch Google Play này đã được gắn với gia đình khác.");
                }

                var currentStatus = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
                return Results.Ok(new BillingActivationResultDto(false, true, currentStatus));
            }

            await using var txScope = await db.BeginImmediateTransactionAsync(cancellationToken);
            var activeFamilyExists = await db.Families
                .AsNoTracking()
                .AnyAsync(f => f.Id == familyId && f.DeletedAtUtc == null, cancellationToken);
            if (!activeFamilyExists)
            {
                await txScope.RollbackAsync(cancellationToken);
                return ApiResults.NotFound("Gia đình của đơn hàng này đã bị xóa.");
            }

            var payment = new PaymentTransaction
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                Provider = PaymentProviderKind.GooglePlay,
                ProviderTransactionId = normalizedOrderId,
                OrderCode = orderCodeGenerator.Next(now),
                PlanCode = plan.Code,
                AmountVnd = plan.PriceVnd,
                Currency = plan.Currency,
                Status = PaymentTransactionStatus.Paid,
                CreatedAtUtc = now,
                PaidAtUtc = now,
                ExpiresAtUtc = now,
                RawWebhookHashSha256 = Convert.ToHexStringLower(
                    SHA256.HashData(Encoding.UTF8.GetBytes(request.PurchaseToken))),
            };
            db.PaymentTransactions.Add(payment);

            await ApplyOrExtendSubscriptionAsync(
                db,
                familyId,
                plan,
                FamilySubscriptionSource.GooglePlay,
                normalizedOrderId,
                now,
                billingOptions.Value.GracePeriodHours,
                cancellationToken);

            db.CloudAuditLogs.Add(CloudAudit.Create(
                familyId,
                deviceId,
                "SubscriptionActivatedGooglePlay",
                now,
                new { planCode = plan.Code, orderId = normalizedOrderId }));

            await db.SaveChangesAsync(cancellationToken);
            await txScope.CommitAsync(cancellationToken);

            var updatedStatus = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
            await BroadcastSubscriptionUpdatedAsync(pushStreams, familyId, plan.Code, now, cancellationToken);
            return Results.Ok(new BillingActivationResultDto(true, false, updatedStatus));
        }
        finally
        {
            ActivationWriteGate.Release();
        }
    }

    private static async Task<IResult> CompleteSandboxCheckoutAsync(
        HttpContext httpContext,
        CloudDbContext db,
        IBillingGateway gateway,
        IFamilyEntitlementEvaluator evaluator,
        PushStreamRegistry pushStreams,
        IOptions<BillingOptions> billingOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ ứng dụng điện thoại phụ huynh mới được xác nhận giao dịch thuê bao.");
        }

        if (!gateway.IsSandbox)
        {
            return ApiResults.Error(
                StatusCodes.Status403Forbidden,
                "sandbox_disabled",
                "Chế độ thanh toán mô phỏng không được bật trên máy chủ này.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        SandboxCompleteCheckoutRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<SandboxCompleteCheckoutRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null || request.OrderCode <= 0)
        {
            return ApiResults.InvalidRequest("Mã đơn hàng không hợp lệ.");
        }

        var familyId = httpContext.User.FamilyId();
        var now = timeProvider.GetUtcNow();
        var pending = await db.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t => t.OrderCode == request.OrderCode && t.FamilyId == familyId,
                cancellationToken);
        if (pending is null)
        {
            return ApiResults.NotFound("Không tìm thấy đơn thanh toán.");
        }

        if (pending.Status == PaymentTransactionStatus.Pending && pending.ExpiresAtUtc <= now)
        {
            return ApiResults.Error(
                StatusCodes.Status410Gone,
                "checkout_expired",
                "Đơn thanh toán mô phỏng đã hết hạn. Vui lòng tạo đơn mới.");
        }

        return await CompleteOrderAtomicallyAsync(
            db,
            evaluator,
            pushStreams,
            billingOptions.Value,
            PaymentProviderKind.Sandbox,
            pending.OrderCode,
            $"sandbox-tx-{pending.OrderCode}",
            pending.AmountVnd,
            now,
            now,
            rawHash: "sandbox",
            expectedFamilyId: familyId,
            cancellationToken);
    }

    private static async Task<IResult> CompleteOrderAtomicallyAsync(
        CloudDbContext db,
        IFamilyEntitlementEvaluator evaluator,
        PushStreamRegistry pushStreams,
        BillingOptions options,
        PaymentProviderKind providerKind,
        long orderCode,
        string providerTransactionId,
        long reportedAmountVnd,
        DateTimeOffset paidAtUtc,
        DateTimeOffset nowUtc,
        string rawHash,
        Guid? expectedFamilyId,
        CancellationToken cancellationToken)
    {
        await ActivationWriteGate.WaitAsync(cancellationToken);
        try
        {
            var existingByTxId = await db.PaymentTransactions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    t => t.Provider == providerKind && t.ProviderTransactionId == providerTransactionId,
                    cancellationToken);
            if (existingByTxId is not null)
            {
                var existingStatus = existingByTxId.FamilyId is { } fid
                    ? await evaluator.EvaluateFamilyAsync(fid, cancellationToken)
                    : null;
                return Results.Ok(new BillingActivationResultDto(false, true, existingStatus));
            }

            var payment = await db.PaymentTransactions
                .FirstOrDefaultAsync(t => t.OrderCode == orderCode, cancellationToken);
            if (payment is null || (expectedFamilyId is { } expected && payment.FamilyId != expected))
            {
                return ApiResults.NotFound("Không tìm thấy đơn thanh toán tương ứng.");
            }

            if (payment.Provider != providerKind)
            {
                return ApiResults.Error(
                    StatusCodes.Status400BadRequest,
                    "provider_mismatch",
                    "Cổng thanh toán của webhook không khớp với đơn hàng.");
            }

            if (payment.Status == PaymentTransactionStatus.Paid)
            {
                var existingStatus = payment.FamilyId is { } fid
                    ? await evaluator.EvaluateFamilyAsync(fid, cancellationToken)
                    : null;
                return Results.Ok(new BillingActivationResultDto(false, true, existingStatus));
            }

            if (payment.Status != PaymentTransactionStatus.Pending)
            {
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "order_not_payable",
                    "Đơn thanh toán đã bị hủy hoặc kết thúc.");
            }

            if (reportedAmountVnd != payment.AmountVnd)
            {
                db.CloudAuditLogs.Add(CloudAudit.Create(
                    payment.FamilyId,
                    null,
                    "BillingWebhookAmountMismatch",
                    nowUtc,
                    new
                    {
                        orderCode,
                        expectedAmountVnd = payment.AmountVnd,
                        reportedAmountVnd,
                    }));
                await db.SaveChangesAsync(cancellationToken);

                return ApiResults.Error(
                    StatusCodes.Status400BadRequest,
                    "amount_mismatch",
                    "Số tiền thanh toán không khớp với đơn hàng.");
            }

            if (payment.FamilyId is not { } familyId)
            {
                return ApiResults.NotFound("Gia đình của đơn hàng này đã bị xóa.");
            }

            var plan = await db.SubscriptionPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Code == payment.PlanCode, cancellationToken);
            if (plan is null)
            {
                return ApiResults.Error(
                    StatusCodes.Status400BadRequest,
                    "invalid_plan",
                    "Gói thuê bao của đơn hàng không còn tồn tại.");
            }

            await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);
            try
            {
                var activeFamilyExists = await db.Families
                    .AsNoTracking()
                    .AnyAsync(f => f.Id == familyId && f.DeletedAtUtc == null, cancellationToken);
                if (!activeFamilyExists)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ApiResults.NotFound("Gia đình của đơn hàng này đã bị xóa.");
                }

                var updatedRows = await db.PaymentTransactions
                    .Where(t => t.Id == payment.Id
                        && t.Provider == providerKind
                        && t.Status == PaymentTransactionStatus.Pending)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(t => t.Status, PaymentTransactionStatus.Paid)
                            .SetProperty(t => t.ProviderTransactionId, providerTransactionId)
                            .SetProperty(t => t.PaidAtUtc, paidAtUtc)
                            .SetProperty(t => t.RawWebhookHashSha256, rawHash),
                        cancellationToken);

                if (updatedRows == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    var currentStatus = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
                    return Results.Ok(new BillingActivationResultDto(false, true, currentStatus));
                }

                var subscriptionSource = providerKind == PaymentProviderKind.Sandbox
                    ? FamilySubscriptionSource.ManualGrant
                    : FamilySubscriptionSource.VietQrPayOs;

                await ApplyOrExtendSubscriptionAsync(
                    db,
                    familyId,
                    plan,
                    subscriptionSource,
                    providerTransactionId,
                    paidAtUtc,
                    options.GracePeriodHours,
                    cancellationToken);

                db.CloudAuditLogs.Add(CloudAudit.Create(
                    familyId,
                    null,
                    "SubscriptionActivatedWebhook",
                    nowUtc,
                    new
                    {
                        orderCode,
                        provider = providerKind.ToString(),
                        planCode = plan.Code,
                        amountVnd = payment.AmountVnd,
                    }));

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync(cancellationToken);
                var currentStatus = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
                return Results.Ok(new BillingActivationResultDto(false, true, currentStatus));
            }
            catch (DbException)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status503ServiceUnavailable,
                    "store_unavailable",
                    "Không lưu được giao dịch thanh toán.");
            }

            var statusDto = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
            await BroadcastSubscriptionUpdatedAsync(pushStreams, familyId, plan.Code, nowUtc, cancellationToken);
            return Results.Ok(new BillingActivationResultDto(true, false, statusDto));
        }
        finally
        {
            ActivationWriteGate.Release();
        }
    }

    internal static async Task ApplyOrExtendSubscriptionAsync(
        CloudDbContext db,
        Guid familyId,
        SubscriptionPlan plan,
        FamilySubscriptionSource source,
        string externalRef,
        DateTimeOffset paidAtUtc,
        int gracePeriodHours,
        CancellationToken cancellationToken)
    {
        await SchoolSeatReleaseHelper.ReleaseForFamilyAsync(
            db,
            familyId,
            paidAtUtc,
            cancellationToken: cancellationToken);

        var existing = await db.FamilySubscriptions
            .FirstOrDefaultAsync(s => s.FamilyId == familyId, cancellationToken);

        var isExtendablePaidSource = existing is not null
            && existing.Source is FamilySubscriptionSource.VietQrPayOs
                or FamilySubscriptionSource.GooglePlay
                or FamilySubscriptionSource.ManualGrant;

        var anchor = isExtendablePaidSource
            && existing!.Status != FamilySubscriptionStatus.Expired
            && existing.CurrentPeriodEndUtc > paidAtUtc
            ? existing.CurrentPeriodEndUtc
            : paidAtUtc;

        var newPeriodEnd = AddPlanCycle(anchor, plan.BillingCycle);
        var newGraceEnd = newPeriodEnd.AddHours(Math.Max(0, gracePeriodHours));

        if (existing is null)
        {
            existing = new FamilySubscription
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                StartedAtUtc = paidAtUtc,
            };
            db.FamilySubscriptions.Add(existing);
        }

        existing.PlanCode = plan.Code;
        existing.Source = source;
        existing.Status = FamilySubscriptionStatus.Active;
        existing.CurrentPeriodEndUtc = newPeriodEnd;
        existing.GraceUntilUtc = newGraceEnd;
        existing.ExternalSubscriptionRef = externalRef;
        existing.SchoolSeatAllocationId = null;
        existing.UpdatedAtUtc = paidAtUtc;
    }

    internal static Task BroadcastSubscriptionUpdatedAsync(
        PushStreamRegistry pushStreams,
        Guid familyId,
        string planCode,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        _ = cancellationToken;
        return pushStreams.SendAsync(
            familyId,
            new Dictionary<string, string>
            {
                ["type"] = "subscription_updated",
                ["planCode"] = planCode,
                ["status"] = "active",
                ["date"] = DateOnly.FromDateTime(nowUtc.UtcDateTime)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            CancellationToken.None);
    }

    private static DateTimeOffset AddPlanCycle(DateTimeOffset anchor, string billingCycle) =>
        billingCycle.Trim().ToLowerInvariant() switch
        {
            "yearly" or "academic_year" => anchor.AddYears(1),
            _ => anchor.AddMonths(1),
        };

    private static async Task<IResult> HandleNonPaidWebhookStatusAsync(
        CloudDbContext db,
        IFamilyEntitlementEvaluator evaluator,
        PaymentProviderKind providerKind,
        long orderCode,
        string normalizedStatus,
        bool markFailed,
        string rawHash,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        await ActivationWriteGate.WaitAsync(cancellationToken);
        try
        {
            var payment = await db.PaymentTransactions
                .FirstOrDefaultAsync(t => t.OrderCode == orderCode, cancellationToken);
            if (payment is null)
            {
                return ApiResults.NotFound("Không tìm thấy đơn thanh toán tương ứng.");
            }

            if (payment.Provider != providerKind)
            {
                return ApiResults.Error(
                    StatusCodes.Status400BadRequest,
                    "provider_mismatch",
                    "Cổng thanh toán của webhook không khớp với đơn hàng.");
            }

            var currentStatus = payment.FamilyId is { } fid
                ? await evaluator.EvaluateFamilyAsync(fid, cancellationToken)
                : null;

            if (!markFailed || payment.Status == PaymentTransactionStatus.Paid)
            {
                return Results.Ok(new BillingActivationResultDto(
                    Activated: false,
                    Duplicate: payment.Status == PaymentTransactionStatus.Paid,
                    currentStatus));
            }

            var updatedRows = await db.PaymentTransactions
                .Where(t => t.Id == payment.Id
                    && t.Provider == providerKind
                    && t.Status == PaymentTransactionStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(t => t.Status, PaymentTransactionStatus.Failed)
                        .SetProperty(t => t.RawWebhookHashSha256, rawHash),
                    cancellationToken);

            if (updatedRows > 0)
            {
                db.CloudAuditLogs.Add(CloudAudit.Create(
                    payment.FamilyId,
                    null,
                    "BillingWebhookOrderNotPaid",
                    nowUtc,
                    new
                    {
                        orderCode,
                        provider = providerKind.ToString(),
                        status = normalizedStatus,
                    }));
                await db.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new BillingActivationResultDto(
                Activated: false,
                Duplicate: updatedRows == 0,
                currentStatus));
        }
        finally
        {
            ActivationWriteGate.Release();
        }
    }

    private static bool TryMapWebhookProvider(string? raw, out PaymentProviderKind kind)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "payos":
            case "vietqr":
                kind = PaymentProviderKind.PayOs;
                return true;
            case "sandbox":
                kind = PaymentProviderKind.Sandbox;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
