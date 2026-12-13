using System.Collections.Concurrent;
using System.Globalization;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public sealed class VoucherRedeemAttemptLimiter(TimeProvider? timeProvider = null)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, FailureBucket> _failures = new();
    private long _lastSweepUtcTicks;

    public int TrackedDeviceCount => _failures.Count;

    public bool IsBlocked(Guid deviceId, out int retryAfterSeconds)
    {
        var now = _timeProvider.GetUtcNow();
        MaybeSweep(now);

        retryAfterSeconds = 0;
        if (!_failures.TryGetValue(deviceId, out var bucket))
        {
            return false;
        }

        var removeEmpty = false;
        try
        {
            lock (bucket.Gate)
            {
                if (bucket.Disposed)
                {
                    return false;
                }

                PruneLocked(bucket.Timestamps, now);
                if (bucket.Timestamps.Count == 0)
                {
                    bucket.Disposed = true;
                    removeEmpty = true;
                    return false;
                }

                if (bucket.Timestamps.Count < MaxFailedAttempts)
                {
                    return false;
                }

                var oldest = bucket.Timestamps[0];
                var remaining = (oldest + Window) - now;
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
                return true;
            }
        }
        finally
        {
            if (removeEmpty)
            {
                ((ICollection<KeyValuePair<Guid, FailureBucket>>)_failures)
                    .Remove(new KeyValuePair<Guid, FailureBucket>(deviceId, bucket));
            }
        }
    }

    public void RecordFailure(Guid deviceId)
    {
        var now = _timeProvider.GetUtcNow();
        MaybeSweep(now);

        while (true)
        {
            var bucket = _failures.GetOrAdd(deviceId, static _ => new FailureBucket());
            lock (bucket.Gate)
            {
                if (bucket.Disposed)
                {
                    continue;
                }

                PruneLocked(bucket.Timestamps, now);
                bucket.Timestamps.Add(now);
                return;
            }
        }
    }

    public void RemoveDevice(Guid deviceId)
    {
        if (_failures.TryRemove(deviceId, out var bucket))
        {
            lock (bucket.Gate)
            {
                bucket.Timestamps.Clear();
                bucket.Disposed = true;
            }
        }
    }

    public void RemoveDevices(IEnumerable<Guid> deviceIds)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        foreach (var deviceId in deviceIds)
        {
            RemoveDevice(deviceId);
        }
    }

    public int SweepExpired(DateTimeOffset? nowOverride = null)
    {
        var now = nowOverride ?? _timeProvider.GetUtcNow();
        Interlocked.Exchange(ref _lastSweepUtcTicks, now.UtcTicks);
        var removed = 0;

        foreach (var entry in _failures)
        {
            var bucket = entry.Value;
            var empty = false;
            lock (bucket.Gate)
            {
                PruneLocked(bucket.Timestamps, now);
                if (bucket.Timestamps.Count == 0)
                {
                    bucket.Disposed = true;
                    empty = true;
                }
            }

            if (empty
                && ((ICollection<KeyValuePair<Guid, FailureBucket>>)_failures)
                    .Remove(new KeyValuePair<Guid, FailureBucket>(entry.Key, bucket)))
            {
                removed++;
            }
        }

        return removed;
    }

    private void MaybeSweep(DateTimeOffset nowUtc)
    {
        var lastTicks = Interlocked.Read(ref _lastSweepUtcTicks);
        if (nowUtc.UtcTicks - lastTicks < SweepInterval.Ticks)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastSweepUtcTicks, nowUtc.UtcTicks, lastTicks) == lastTicks)
        {
            SweepExpired(nowUtc);
        }
    }

    private static void PruneLocked(List<DateTimeOffset> list, DateTimeOffset now) =>
        list.RemoveAll(t => now - t >= Window);

    private sealed class FailureBucket
    {
        public object Gate { get; } = new();
        public List<DateTimeOffset> Timestamps { get; } = new(MaxFailedAttempts + 1);
        public bool Disposed { get; set; }
    }
}

public sealed class SchoolVoucherRedemptionService(
    CloudDbContext db,
    IFamilyEntitlementEvaluator evaluator,
    PushStreamRegistry pushStreams,
    VoucherRedeemAttemptLimiter attemptLimiter,
    IOptions<BillingOptions> billingOptions,
    TimeProvider timeProvider)
{
    private static SemaphoreSlim RedeemWriteGate => SchoolSeatReleaseHelper.SeatMutationGate;
    private readonly BillingOptions _options = billingOptions.Value;

    public async Task<IResult> RedeemAsync(
        Guid familyId,
        Guid callerDeviceId,
        string? rawVoucherCode,
        HttpResponse httpResponse,
        CancellationToken cancellationToken)
    {
        if (attemptLimiter.IsBlocked(callerDeviceId, out var retryAfterSeconds))
        {
            httpResponse.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return ApiResults.Error(
                StatusCodes.Status429TooManyRequests,
                "voucher_rate_limited",
                "Bạn đã nhập sai mã kích hoạt quá 5 lần trong 15 phút. Vui lòng thử lại sau.");
        }

        if (!SchoolVoucherCodeGenerator.TryNormalizeAndValidate(rawVoucherCode, out var normalizedCode))
        {
            attemptLimiter.RecordFailure(callerDeviceId);
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_voucher",
                "Mã kích hoạt trường học không đúng định dạng EDU-SCH-XXXX-XXXX.");
        }

        var codeHash = SchoolVoucherCodeGenerator.HashCode(normalizedCode);
        var now = timeProvider.GetUtcNow();

        await RedeemWriteGate.WaitAsync(cancellationToken);
        try
        {
            var voucher = await db.SchoolVouchers
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.VoucherCodeHash == codeHash, cancellationToken);
            if (voucher is null)
            {
                attemptLimiter.RecordFailure(callerDeviceId);
                return ApiResults.Error(
                    StatusCodes.Status404NotFound,
                    "invalid_voucher",
                    "Mã kích hoạt trường học không tồn tại.");
            }

            if (voucher.RevokedAtUtc is not null
                || (voucher.RedeemExpiresAtUtc is { } redeemExp && redeemExp < now))
            {
                return ApiResults.Error(
                    StatusCodes.Status410Gone,
                    "voucher_expired",
                    "Mã kích hoạt này đã hết hạn nhập hoặc đã bị thu hồi.");
            }

            var school = await db.SchoolOrganizations
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == voucher.SchoolOrganizationId, cancellationToken);
            if (school is null)
            {
                return ApiResults.NotFound("Không tìm thấy đơn vị trường học phát hành mã.");
            }

            if (school.Status == SchoolOrganizationStatus.Suspended)
            {
                return ApiResults.Error(
                    StatusCodes.Status403Forbidden,
                    "school_suspended",
                    "Gói bản quyền của nhà trường đang tạm dừng.");
            }

            if (school.Status == SchoolOrganizationStatus.Expired || school.ContractExpiresAtUtc <= now)
            {
                return ApiResults.Error(
                    StatusCodes.Status410Gone,
                    "voucher_expired",
                    "Hợp đồng gói tập thể của nhà trường đã hết hạn.");
            }

            // Idempotent re-redemption by the same family in the same school organization
            var existingAllocation = await db.SchoolSeatAllocations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    a => a.SchoolOrganizationId == school.Id && a.FamilyId == familyId,
                    cancellationToken);
            if (existingAllocation is not null)
            {
                var currentStatus = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
                return Results.Ok(new RedeemVoucherResponse(
                    Redeemed: false,
                    school.SchoolName,
                    existingAllocation.ClassLabel,
                    existingAllocation.ExpiresAtUtc,
                    currentStatus!));
            }

            var activeFamilyExists = await db.Families
                .AsNoTracking()
                .AnyAsync(f => f.Id == familyId && f.DeletedAtUtc == null, cancellationToken);
            if (!activeFamilyExists)
            {
                return ApiResults.NotFound("Gia đình không tồn tại hoặc đã bị xóa.");
            }

            var existingPaidSub = await db.FamilySubscriptions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.FamilyId == familyId, cancellationToken);
            if (existingPaidSub is not null
                && existingPaidSub.Status is FamilySubscriptionStatus.Active
                    or FamilySubscriptionStatus.Cancelled
                    or FamilySubscriptionStatus.PastDue
                && existingPaidSub.Source is FamilySubscriptionSource.VietQrPayOs
                    or FamilySubscriptionSource.GooglePlay
                    or FamilySubscriptionSource.ManualGrant
                && existingPaidSub.CurrentPeriodEndUtc > now
                && existingPaidSub.CurrentPeriodEndUtc > school.ContractExpiresAtUtc)
            {
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "active_subscription_longer",
                    "Gia đình đang có gói cá nhân trả phí còn thời hạn dài hơn hợp đồng mã trường học này.");
            }

            await using var transaction = await db.BeginImmediateTransactionAsync(cancellationToken);

            // 1. Atomic conditional voucher counter increment
            var voucherRows = await db.SchoolVouchers
                .Where(v => v.Id == voucher.Id
                    && v.RevokedAtUtc == null
                    && v.RedeemedCount < v.MaxRedemptions)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(v => v.RedeemedCount, v => v.RedeemedCount + 1),
                    cancellationToken);
            if (voucherRows == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "voucher_exhausted",
                    "Mã kích hoạt này đã được sử dụng hết số lượt cho phép.");
            }

            // 2. Atomic conditional school seat pool increment
            var schoolRows = await db.SchoolOrganizations
                .Where(o => o.Id == school.Id
                    && o.Status == SchoolOrganizationStatus.Active
                    && o.ActivatedSeatsCount < o.TotalPurchasedSeats)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(o => o.ActivatedSeatsCount, o => o.ActivatedSeatsCount + 1)
                        .SetProperty(o => o.UpdatedAtUtc, now),
                    cancellationToken);
            if (schoolRows == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApiResults.Error(
                    StatusCodes.Status409Conflict,
                    "school_seats_exhausted",
                    "Nhà trường đã sử dụng hết tổng số suất bản quyền trong hợp đồng.");
            }

            // Release any seat previously allocated from a different school organization before linking the new seat.
            await SchoolSeatReleaseHelper.ReleaseForFamilyAsync(
                db,
                familyId,
                now,
                excludeSchoolOrganizationId: school.Id,
                cancellationToken: cancellationToken);

            var allocation = new SchoolSeatAllocation
            {
                Id = Guid.NewGuid(),
                SchoolOrganizationId = school.Id,
                SchoolVoucherId = voucher.Id,
                FamilyId = familyId,
                ClassLabel = voucher.ClassLabel,
                AllocatedAtUtc = now,
                ExpiresAtUtc = school.ContractExpiresAtUtc,
            };
            db.SchoolSeatAllocations.Add(allocation);

            var sub = await db.FamilySubscriptions
                .FirstOrDefaultAsync(s => s.FamilyId == familyId, cancellationToken);
            var graceEnd = school.ContractExpiresAtUtc.AddHours(Math.Max(0, _options.GracePeriodHours));

            if (sub is null)
            {
                sub = new FamilySubscription
                {
                    Id = Guid.NewGuid(),
                    FamilyId = familyId,
                    StartedAtUtc = now,
                };
                db.FamilySubscriptions.Add(sub);
            }

            sub.PlanCode = school.PlanCode;
            sub.Source = FamilySubscriptionSource.SchoolVoucher;
            sub.Status = FamilySubscriptionStatus.Active;
            sub.CurrentPeriodEndUtc = school.ContractExpiresAtUtc;
            sub.GraceUntilUtc = graceEnd;
            sub.SchoolSeatAllocationId = allocation.Id;
            sub.ExternalSubscriptionRef = school.SchoolCode;
            sub.UpdatedAtUtc = now;

            db.CloudAuditLogs.Add(CloudAudit.Create(
                familyId,
                callerDeviceId,
                "SchoolVoucherRedeemed",
                now,
                new { schoolCode = school.SchoolCode, classLabel = voucher.ClassLabel }));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var statusDto = await evaluator.EvaluateFamilyAsync(familyId, cancellationToken);
            await BillingCheckoutEndpoints.BroadcastSubscriptionUpdatedAsync(
                pushStreams,
                familyId,
                school.PlanCode,
                now,
                cancellationToken);

            return Results.Ok(new RedeemVoucherResponse(
                Redeemed: true,
                school.SchoolName,
                voucher.ClassLabel,
                school.ContractExpiresAtUtc,
                statusDto!));
        }
        finally
        {
            RedeemWriteGate.Release();
        }
    }
}
