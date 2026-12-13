using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public static class SchoolAdminEndpoints
{
    public const int MaxBatchVouchers = 2000;
    public const int MaxTotalSeats = 100_000;

    public static IEndpointRouteBuilder MapSchoolAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/school-admin/organizations", CreateOrganizationAsync)
            .RequireRateLimiting(RateLimitPolicies.Token);

        var schoolGroup = endpoints.MapGroup("/school-admin")
            .RequireAuthorization(AuthorizationPolicies.SchoolAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        schoolGroup.MapPost("/vouchers/batch", IssueVoucherBatchAsync);
        schoolGroup.MapGet("/vouchers/export.csv", ExportVouchersCsvAsync);
        schoolGroup.MapGet("/seats/summary", GetSeatSummaryAsync);

        endpoints.MapPost("/billing/redeem-voucher", RedeemVoucherAsync)
            .RequireAuthorization(AuthorizationPolicies.FamilyAdmin)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> CreateOrganizationAsync(
        HttpContext httpContext,
        CloudDbContext db,
        IOptions<BillingOptions> billingOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var configuredPlatformKey = billingOptions.Value.PlatformAdminApiKey?.Trim();
        var providedPlatformKey = httpContext.Request.Headers[SchoolAdminAuthenticationDefaults.PlatformHeaderName]
            .ToString()
            .Trim();

        if (string.IsNullOrEmpty(configuredPlatformKey)
            || string.IsNullOrEmpty(providedPlatformKey)
            || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(configuredPlatformKey)),
                SHA256.HashData(Encoding.UTF8.GetBytes(providedPlatformKey))))
        {
            httpContext.Items[PreAuthGuardMiddleware.AuthFailedItemKey] = true;
            return ApiResults.Error(
                StatusCodes.Status401Unauthorized,
                "invalid_platform_admin_key",
                "Khóa quản trị nền tảng không hợp lệ.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        CreateSchoolOrgRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<CreateSchoolOrgRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        var schoolCode = request?.SchoolCode?.Trim().ToUpperInvariant();
        var schoolName = request?.SchoolName?.Trim();
        if (string.IsNullOrWhiteSpace(schoolCode)
            || schoolCode.Length > 48
            || schoolCode.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(schoolName)
            || schoolName.Length > 200
            || schoolName.Any(char.IsControl))
        {
            return ApiResults.InvalidRequest("Mã trường hoặc tên trường không hợp lệ.");
        }

        var now = timeProvider.GetUtcNow();
        if (request!.TotalPurchasedSeats is < 1 or > MaxTotalSeats)
        {
            return ApiResults.InvalidRequest($"Số suất mua phải nằm trong khoảng 1..{MaxTotalSeats}.");
        }

        if (request.ContractExpiresAtUtc <= now)
        {
            return ApiResults.InvalidRequest("Ngày hết hạn hợp đồng trường học phải ở tương lai.");
        }

        var exists = await db.SchoolOrganizations
            .AsNoTracking()
            .AnyAsync(o => o.SchoolCode == schoolCode, cancellationToken);
        if (exists)
        {
            return ApiResults.Error(
                StatusCodes.Status409Conflict,
                "school_code_exists",
                "Mã trường học này đã tồn tại.");
        }

        var (rawAdminKey, adminKeyHash) = SchoolAdminKeyGenerator.Create();
        var org = new SchoolOrganization
        {
            Id = Guid.NewGuid(),
            SchoolCode = schoolCode,
            SchoolName = schoolName,
            Province = NormalizeOptional(request.Province, 64),
            ContactEmail = NormalizeOptional(request.ContactEmail, 160),
            PlanCode = SubscriptionPlanCodes.B2BSchoolStandard,
            TotalPurchasedSeats = request.TotalPurchasedSeats,
            ActivatedSeatsCount = 0,
            ContractStartsAtUtc = now,
            ContractExpiresAtUtc = request.ContractExpiresAtUtc,
            AllowLiveSnapshotFeature = request.AllowLiveSnapshotFeature,
            AdminApiKeyHash = adminKeyHash,
            Status = SchoolOrganizationStatus.Active,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        db.SchoolOrganizations.Add(org);
        db.CloudAuditLogs.Add(CloudAudit.Create(
            null,
            null,
            "SchoolOrganizationCreated",
            now,
            new { schoolCode = org.SchoolCode, seats = org.TotalPurchasedSeats }));
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new CreateSchoolOrgResponse(
            org.Id,
            org.SchoolCode,
            org.SchoolName,
            org.TotalPurchasedSeats,
            org.ContractExpiresAtUtc,
            org.AllowLiveSnapshotFeature,
            rawAdminKey));
    }

    private static async Task<IResult> IssueVoucherBatchAsync(
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!TryGetSchoolId(httpContext, out var schoolId))
        {
            return ApiResults.Forbidden("Không xác định được đơn vị trường học.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        IssueVoucherBatchRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<IssueVoucherBatchRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null || request.Count is < 1 or > MaxBatchVouchers)
        {
            return ApiResults.InvalidRequest($"Số lượng mã phát hành mỗi lô phải từ 1 đến {MaxBatchVouchers}.");
        }

        SchoolVoucherKind kind;
        var rawKind = request.Kind?.Trim().ToLowerInvariant();
        if (rawKind == "single_use")
        {
            kind = SchoolVoucherKind.SingleUse;
        }
        else if (rawKind == "class_pool")
        {
            kind = SchoolVoucherKind.ClassPool;
        }
        else
        {
            return ApiResults.InvalidRequest("Loại mã phát hành phải là single_use hoặc class_pool.");
        }

        var maxRedemptions = kind == SchoolVoucherKind.SingleUse
            ? 1
            : request.MaxRedemptionsPerVoucher;
        if (maxRedemptions is < 1 or > 5000)
        {
            return ApiResults.InvalidRequest("Giới hạn số lượt kích hoạt của mã lớp phải từ 1 đến 5000.");
        }

        var classLabel = NormalizeOptional(request.ClassLabel, 32);
        var school = await db.SchoolOrganizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == schoolId, cancellationToken);
        if (school is null)
        {
            return ApiResults.NotFound("Không tìm thấy đơn vị trường học.");
        }

        var now = timeProvider.GetUtcNow();
        if (school.Status == SchoolOrganizationStatus.Suspended)
        {
            return ApiResults.Error(
                StatusCodes.Status403Forbidden,
                "school_suspended",
                "Hợp đồng của đơn vị trường học đang bị tạm ngưng.");
        }

        if (school.Status == SchoolOrganizationStatus.Expired || school.ContractExpiresAtUtc <= now)
        {
            return ApiResults.Error(
                StatusCodes.Status410Gone,
                "school_contract_expired",
                "Hợp đồng bản quyền của nhà trường đã hết hạn.");
        }

        if (request.RedeemExpiresAtUtc is { } redeemExpiresAt && redeemExpiresAt <= now)
        {
            return ApiResults.InvalidRequest("Thời hạn đổi mã kích hoạt phải ở tương lai.");
        }

        var batchId = Guid.NewGuid();
        List<SchoolVoucher> entities = [];
        for (var attempt = 0; attempt < 3; attempt++)
        {
            entities = new List<SchoolVoucher>(request.Count);
            var seenHashes = new HashSet<string>(StringComparer.Ordinal);

            while (entities.Count < request.Count)
            {
                var needed = request.Count - entities.Count;
                var candidates = new List<(string Code, string Hash)>(needed);
                while (candidates.Count < needed)
                {
                    var code = SchoolVoucherCodeGenerator.Generate();
                    var hash = SchoolVoucherCodeGenerator.HashCode(code);
                    if (seenHashes.Add(hash))
                    {
                        candidates.Add((code, hash));
                    }
                }

                var candidateHashes = candidates.Select(c => c.Hash).ToList();
                var existingInDb = (await db.SchoolVouchers
                        .AsNoTracking()
                        .Where(v => candidateHashes.Contains(v.VoucherCodeHash))
                        .Select(v => v.VoucherCodeHash)
                        .ToListAsync(cancellationToken))
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var (code, hash) in candidates)
                {
                    if (existingInDb.Contains(hash))
                    {
                        continue;
                    }

                    entities.Add(new SchoolVoucher
                    {
                        Id = Guid.NewGuid(),
                        SchoolOrganizationId = school.Id,
                        BatchId = batchId,
                        VoucherCode = code,
                        VoucherCodeHash = hash,
                        Kind = kind,
                        ClassLabel = classLabel,
                        MaxRedemptions = maxRedemptions,
                        RedeemedCount = 0,
                        RedeemExpiresAtUtc = request.RedeemExpiresAtUtc,
                        CreatedAtUtc = now,
                    });
                }
            }

            var audit = CloudAudit.Create(
                null,
                null,
                "SchoolVoucherBatchIssued",
                now,
                new { schoolCode = school.SchoolCode, batchId, count = entities.Count, classLabel });
            db.SchoolVouchers.AddRange(entities);
            db.CloudAuditLogs.Add(audit);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt < 2)
            {
                foreach (var entity in entities)
                {
                    db.Entry(entity).State = EntityState.Detached;
                }

                db.Entry(audit).State = EntityState.Detached;
            }
        }

        var kindSlug = kind == SchoolVoucherKind.SingleUse ? "single_use" : "class_pool";
        var dtos = entities
            .Select(e => new IssuedSchoolVoucherDto(
                e.Id,
                e.VoucherCode,
                kindSlug,
                e.ClassLabel,
                e.MaxRedemptions,
                e.RedeemExpiresAtUtc))
            .ToList();

        return Results.Ok(new IssueVoucherBatchResponse(batchId, school.Id, school.SchoolName, dtos, now));
    }

    private static async Task<IResult> ExportVouchersCsvAsync(
        Guid? batchId,
        string? classLabel,
        HttpContext httpContext,
        CloudDbContext db,
        CancellationToken cancellationToken)
    {
        if (!TryGetSchoolId(httpContext, out var schoolId))
        {
            return ApiResults.Forbidden("Không xác định được đơn vị trường học.");
        }

        var school = await db.SchoolOrganizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == schoolId, cancellationToken);
        if (school is null)
        {
            return ApiResults.NotFound("Không tìm thấy đơn vị trường học.");
        }

        var query = db.SchoolVouchers
            .AsNoTracking()
            .Where(v => v.SchoolOrganizationId == schoolId);

        if (batchId is { } bid && bid != Guid.Empty)
        {
            query = query.Where(v => v.BatchId == bid);
        }

        if (!string.IsNullOrWhiteSpace(classLabel))
        {
            var trimmedClass = classLabel.Trim();
            query = query.Where(v => v.ClassLabel == trimmedClass);
        }

        var vouchers = await query
            .OrderBy(v => v.ClassLabel)
            .ThenBy(v => v.CreatedAtUtc)
            .ThenBy(v => v.VoucherCode)
            .ToListAsync(cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("SchoolCode,ClassLabel,VoucherCode,Kind,MaxRedemptions,RedeemedCount,ContractExpiresUtc");
        foreach (var v in vouchers)
        {
            var kindText = v.Kind == SchoolVoucherKind.SingleUse ? "single_use" : "class_pool";
            sb.Append(EscapeCsvCell(school.SchoolCode)).Append(',')
              .Append(EscapeCsvCell(v.ClassLabel ?? string.Empty)).Append(',')
              .Append(EscapeCsvCell(v.VoucherCode)).Append(',')
              .Append(EscapeCsvCell(kindText)).Append(',')
              .Append(v.MaxRedemptions.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(v.RedeemedCount.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(EscapeCsvCell(school.ContractExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture)))
              .AppendLine();
        }

        // UTF-8 with BOM so Excel opens Vietnamese class/school text cleanly.
        var preamble = Encoding.UTF8.GetPreamble();
        var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
        var csvBytes = new byte[preamble.Length + bodyBytes.Length];
        Buffer.BlockCopy(preamble, 0, csvBytes, 0, preamble.Length);
        Buffer.BlockCopy(bodyBytes, 0, csvBytes, preamble.Length, bodyBytes.Length);

        return Results.File(csvBytes, "text/csv; charset=utf-8", $"edufocus-vouchers-{school.SchoolCode}.csv");
    }

    private static async Task<IResult> GetSeatSummaryAsync(
        HttpContext httpContext,
        CloudDbContext db,
        CancellationToken cancellationToken)
    {
        if (!TryGetSchoolId(httpContext, out var schoolId))
        {
            return ApiResults.Forbidden("Không xác định được đơn vị trường học.");
        }

        var school = await db.SchoolOrganizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == schoolId, cancellationToken);
        if (school is null)
        {
            return ApiResults.NotFound("Không tìm thấy đơn vị trường học.");
        }

        // INV-B2B-01: Query ONLY SchoolVouchers and SchoolSeatAllocations aggregates — NEVER family activity/reports!
        var voucherGroups = await db.SchoolVouchers
            .AsNoTracking()
            .Where(v => v.SchoolOrganizationId == schoolId && v.RevokedAtUtc == null)
            .GroupBy(v => v.ClassLabel ?? "Chưa phân lớp")
            .Select(g => new { ClassLabel = g.Key, IssuedCount = g.Count() })
            .ToListAsync(cancellationToken);

        var allocationGroups = await db.SchoolSeatAllocations
            .AsNoTracking()
            .Where(a => a.SchoolOrganizationId == schoolId)
            .GroupBy(a => a.ClassLabel ?? "Chưa phân lớp")
            .Select(g => new { ClassLabel = g.Key, ActivatedCount = g.Count() })
            .ToListAsync(cancellationToken);

        var allClasses = voucherGroups.Select(g => g.ClassLabel)
            .Union(allocationGroups.Select(g => g.ClassLabel), StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();

        var issuedMap = voucherGroups.ToDictionary(g => g.ClassLabel, g => g.IssuedCount, StringComparer.Ordinal);
        var activeMap = allocationGroups.ToDictionary(g => g.ClassLabel, g => g.ActivatedCount, StringComparer.Ordinal);

        var breakdown = allClasses
            .Select(c => new ClassSeatBreakdownDto(
                c,
                issuedMap.GetValueOrDefault(c, 0),
                activeMap.GetValueOrDefault(c, 0)))
            .ToList();

        var statusSlug = school.Status switch
        {
            SchoolOrganizationStatus.Active => "active",
            SchoolOrganizationStatus.Suspended => "suspended",
            _ => "expired",
        };

        return Results.Ok(new SchoolSeatSummaryDto(
            school.Id,
            school.SchoolCode,
            school.SchoolName,
            school.TotalPurchasedSeats,
            school.ActivatedSeatsCount,
            Math.Max(0, school.TotalPurchasedSeats - school.ActivatedSeatsCount),
            school.ContractStartsAtUtc,
            school.ContractExpiresAtUtc,
            school.AllowLiveSnapshotFeature,
            statusSlug,
            breakdown));
    }

    private static async Task<IResult> RedeemVoucherAsync(
        HttpContext httpContext,
        SchoolVoucherRedemptionService redemptionService,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ ứng dụng điện thoại phụ huynh mới được đổi mã kích hoạt trường học.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        RedeemVoucherRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<RedeemVoucherRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        return await redemptionService.RedeemAsync(
            httpContext.User.FamilyId(),
            httpContext.User.DeviceId(),
            request?.VoucherCode,
            httpContext.Response,
            cancellationToken);
    }

    internal static string EscapeCsvCell(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = value;
        if (safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safe = "'" + safe;
        }

        if (safe.AsSpan().IndexOfAny([',', '"', '\r', '\n']) >= 0)
        {
            return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return safe;
    }

    private static bool TryGetSchoolId(HttpContext context, out Guid schoolId)
    {
        var raw = context.User.FindFirst(SchoolAdminAuthenticationDefaults.SchoolIdClaim)?.Value;
        return Guid.TryParse(raw, out schoolId) && schoolId != Guid.Empty;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Any(char.IsControl))
        {
            return null;
        }

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
