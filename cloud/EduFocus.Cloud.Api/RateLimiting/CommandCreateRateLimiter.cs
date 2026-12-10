using System.Globalization;
using System.Threading.RateLimiting;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;

namespace EduFocus.Cloud.Api.RateLimiting;

/// <summary>
/// Per-mobile-device hourly quota for remote protection commands, applied alongside the
/// shared 120 requests/minute/token policy (<see cref="RateLimitPolicies.Token"/>).
/// </summary>
public sealed class CommandCreateRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    public CommandCreateRateLimiter(RateLimitOptions options)
    {
        var permitLimit = Math.Max(1, options.CommandCreatePerHour);
        _limiter = PartitionedRateLimiter.Create<string, string>(deviceKey =>
            RateLimitPartition.GetFixedWindowLimiter(
                deviceKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }));
    }

    public IResult? TryAcquireOrReject(HttpContext httpContext)
    {
        var key = "cmd:" + RateLimitSetup.TokenKey(httpContext);
        using var lease = _limiter.AttemptAcquire(key, permitCount: 1);
        if (lease.IsAcquired)
        {
            return null;
        }

        if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            httpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }

        return ApiResults.Error(
            StatusCodes.Status429TooManyRequests,
            "rate_limited",
            "Quá nhiều lệnh điều khiển. Vui lòng thử lại sau.");
    }

    public void Dispose() => _limiter.Dispose();
}
