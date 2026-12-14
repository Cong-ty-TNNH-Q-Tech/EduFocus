using System.Collections.Concurrent;
using System.Globalization;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Contracts.Billing;

namespace EduFocus.Cloud.Api.Snapshots;

/// <summary>
/// Enforces strict anti-abuse snapshot limits per family (<c>ADR-24 §2 S3</c>, <c>ADR-25 §2</c>):
/// 1. Hard 60-second cooldown between snapshot commands (<c>1 / 60s</c>).
/// 2. Maximum 6 snapshot commands per rolling 1-hour window (<c>6 / hour</c>).
/// 3. Trial families (<c>trial_family</c>) are capped at 30 snapshot commands per 24 hours.
/// </summary>
public sealed class SnapshotRateLimiter
{
    public static readonly TimeSpan CooldownWindow = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan HourlyWindow = TimeSpan.FromHours(1);
    public static readonly TimeSpan DailyWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);

    public const int MaxPerHour = 6;
    public const int MaxPerDayTrial = 30;

    private readonly ConcurrentDictionary<Guid, FamilyWindow> _windows = new();
    private long _lastSweepUtcTicks;

    public int TrackedFamilyCount => _windows.Count;

    public IResult? TryAcquireOrReject(
        HttpContext httpContext,
        Guid familyId,
        string? planCode,
        DateTimeOffset nowUtc)
    {
        MaybeSweep(nowUtc);

        while (true)
        {
            var bucket = _windows.GetOrAdd(familyId, static _ => new FamilyWindow());
            lock (bucket.Gate)
            {
                if (bucket.Disposed)
                {
                    continue;
                }

                var dayCutoff = nowUtc - DailyWindow;
                bucket.Timestamps.RemoveAll(ts => ts <= dayCutoff);

                if (bucket.Timestamps.Count > 0)
                {
                    var latest = bucket.Timestamps[^1];
                    var cooldownElapsed = nowUtc - latest;
                    if (cooldownElapsed < CooldownWindow)
                    {
                        var retrySeconds = Math.Max(1, (int)Math.Ceiling((CooldownWindow - cooldownElapsed).TotalSeconds));
                        httpContext.Response.Headers.RetryAfter = retrySeconds.ToString(CultureInfo.InvariantCulture);
                        return ApiResults.Error(
                            StatusCodes.Status429TooManyRequests,
                            "snapshot_cooldown",
                            $"Mỗi lần xem ảnh nhanh cần cách nhau ít nhất 60 giây. Vui lòng thử lại sau {retrySeconds} giây.");
                    }
                }

                var hourCutoff = nowUtc - HourlyWindow;
                var recentHour = bucket.Timestamps.Where(ts => ts > hourCutoff).OrderBy(ts => ts).ToList();
                if (recentHour.Count >= MaxPerHour)
                {
                    var oldestInHour = recentHour[0];
                    var retrySeconds = Math.Max(1, (int)Math.Ceiling((oldestInHour + HourlyWindow - nowUtc).TotalSeconds));
                    httpContext.Response.Headers.RetryAfter = retrySeconds.ToString(CultureInfo.InvariantCulture);
                    return ApiResults.Error(
                        StatusCodes.Status429TooManyRequests,
                        "rate_limited",
                        "Gia đình đã đạt giới hạn tối đa 6 lần xem ảnh nhanh mỗi giờ. Vui lòng thử lại sau.");
                }

                if (string.Equals(planCode, SubscriptionPlanCodes.TrialFamily, StringComparison.OrdinalIgnoreCase)
                    && bucket.Timestamps.Count >= MaxPerDayTrial)
                {
                    var oldestInDay = bucket.Timestamps[0];
                    var retrySeconds = Math.Max(1, (int)Math.Ceiling((oldestInDay + DailyWindow - nowUtc).TotalSeconds));
                    httpContext.Response.Headers.RetryAfter = retrySeconds.ToString(CultureInfo.InvariantCulture);
                    return ApiResults.Error(
                        StatusCodes.Status429TooManyRequests,
                        "trial_snapshot_limit_reached",
                        "Gói dùng thử giới hạn tối đa 30 lần xem ảnh nhanh mỗi ngày. Nâng cấp Gói Gia đình để mở hạn mức 6 lần/giờ.");
                }

                bucket.Timestamps.Add(nowUtc);
                return null;
            }
        }
    }

    public void ReleaseReservation(Guid familyId, DateTimeOffset reservedAtUtc)
    {
        if (!_windows.TryGetValue(familyId, out var bucket))
        {
            return;
        }

        var becameEmpty = false;
        lock (bucket.Gate)
        {
            for (var i = bucket.Timestamps.Count - 1; i >= 0; i--)
            {
                if (bucket.Timestamps[i] == reservedAtUtc)
                {
                    bucket.Timestamps.RemoveAt(i);
                    break;
                }
            }

            if (bucket.Timestamps.Count == 0)
            {
                bucket.Disposed = true;
                becameEmpty = true;
            }
        }

        if (becameEmpty)
        {
            ((ICollection<KeyValuePair<Guid, FamilyWindow>>)_windows)
                .Remove(new KeyValuePair<Guid, FamilyWindow>(familyId, bucket));
        }
    }

    public void RemoveFamily(Guid familyId)
    {
        if (_windows.TryRemove(familyId, out var bucket))
        {
            lock (bucket.Gate)
            {
                bucket.Timestamps.Clear();
                bucket.Disposed = true;
            }
        }
    }

    public int SweepExpired(DateTimeOffset nowUtc)
    {
        Interlocked.Exchange(ref _lastSweepUtcTicks, nowUtc.UtcTicks);
        var dayCutoff = nowUtc - DailyWindow;
        var removed = 0;

        foreach (var entry in _windows)
        {
            var bucket = entry.Value;
            var empty = false;
            lock (bucket.Gate)
            {
                bucket.Timestamps.RemoveAll(ts => ts <= dayCutoff);
                if (bucket.Timestamps.Count == 0)
                {
                    bucket.Disposed = true;
                    empty = true;
                }
            }

            if (empty
                && ((ICollection<KeyValuePair<Guid, FamilyWindow>>)_windows)
                    .Remove(new KeyValuePair<Guid, FamilyWindow>(entry.Key, bucket)))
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

    private sealed class FamilyWindow
    {
        public object Gate { get; } = new();
        public List<DateTimeOffset> Timestamps { get; } = [];
        public bool Disposed { get; set; }
    }
}
