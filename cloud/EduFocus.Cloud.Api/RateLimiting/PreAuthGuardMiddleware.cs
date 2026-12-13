using System.Collections.Concurrent;
using System.Globalization;
using System.Threading.RateLimiting;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Common;

namespace EduFocus.Cloud.Api.RateLimiting;

/// <summary>
/// Runs after <c>UseForwardedHeaders</c> and strictly BEFORE <c>UseAuthentication</c>
/// (#173) so floods of malformed or random Bearer tokens are throttled or rejected
/// per client IP before computing SHA-256 hashes or querying SQLite.
/// </summary>
public sealed class PreAuthGuardState : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly PartitionedRateLimiter<HttpContext> _ipLimiter;
    private readonly ConcurrentDictionary<string, InvalidAuthWindow> _invalidWindows = new(StringComparer.Ordinal);
    private readonly int _invalidAuthLimit;
    private readonly TimeProvider _timeProvider;
    private long _operationCounter;

    public PreAuthGuardState(RateLimitOptions limits, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _invalidAuthLimit = Math.Max(1, limits.InvalidAuthPerMinute);

        var preAuthLimit = Math.Max(1, limits.PreAuthRequestsPerMinute);
        _ipLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                $"preauth:{ClientIpKey(context)}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = preAuthLimit,
                    Window = Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }));
    }

    public ValueTask<RateLimitLease> AcquireIpLeaseAsync(HttpContext context, CancellationToken cancellationToken) =>
        _ipLimiter.AcquireAsync(context, 1, cancellationToken);

    public bool IsInvalidAuthBlocked(string ipKey, out int retryAfterSeconds)
    {
        var now = _timeProvider.GetUtcNow();
        MaybeSweep(now);

        if (_invalidWindows.TryGetValue(ipKey, out var entry))
        {
            lock (entry)
            {
                if (!entry.Removed && now < entry.ExpiresAtUtc && entry.Count >= _invalidAuthLimit)
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((entry.ExpiresAtUtc - now).TotalSeconds));
                    return true;
                }
            }
        }

        retryAfterSeconds = 0;
        return false;
    }

    public bool RecordInvalidAuthAndCheckExceeded(string ipKey, out int retryAfterSeconds)
    {
        var now = _timeProvider.GetUtcNow();
        while (true)
        {
            var entry = _invalidWindows.GetOrAdd(ipKey, _ => new InvalidAuthWindow(now + Window));
            lock (entry)
            {
                if (entry.Removed)
                {
                    continue;
                }

                if (now >= entry.ExpiresAtUtc)
                {
                    entry.Count = 0;
                    entry.ExpiresAtUtc = now + Window;
                }

                entry.Count++;
                if (entry.Count > _invalidAuthLimit)
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((entry.ExpiresAtUtc - now).TotalSeconds));
                    return true;
                }

                retryAfterSeconds = 0;
                return false;
            }
        }
    }

    public static string ClientIpKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public void Dispose() => _ipLimiter.Dispose();

    private void MaybeSweep(DateTimeOffset now)
    {
        if ((Interlocked.Increment(ref _operationCounter) & 0xFF) != 0)
            return;

        var dictionary = (ICollection<KeyValuePair<string, InvalidAuthWindow>>)_invalidWindows;
        foreach (var pair in _invalidWindows)
        {
            var shouldRemove = false;
            lock (pair.Value)
            {
                if (now >= pair.Value.ExpiresAtUtc)
                {
                    pair.Value.Removed = true;
                    shouldRemove = true;
                }
            }

            if (shouldRemove)
            {
                dictionary.Remove(pair);
            }
        }
    }

    private sealed class InvalidAuthWindow(DateTimeOffset expiresAtUtc)
    {
        public int Count;
        public DateTimeOffset ExpiresAtUtc = expiresAtUtc;
        public bool Removed;
    }
}

public sealed class PreAuthGuardMiddleware(RequestDelegate next, PreAuthGuardState state)
{
    public const string AuthFailedItemKey = "EduFocus.AuthFailed";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/healthz", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        using var ipLease = await state.AcquireIpLeaseAsync(context, context.RequestAborted);
        if (!ipLease.IsAcquired)
        {
            var retryAfterSeconds = ipLease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                : 60;
            await WriteRateLimitedAsync(context, retryAfterSeconds);
            return;
        }

        var ipKey = PreAuthGuardState.ClientIpKey(context);
        var authHeader = context.Request.Headers.Authorization.ToString();
        var schoolKeyHeader = context.Request.Headers[SchoolAdminAuthenticationDefaults.HeaderName].ToString();
        var platformKeyHeader = context.Request.Headers[SchoolAdminAuthenticationDefaults.PlatformHeaderName].ToString();

        var isWebhookRequest = context.Request.Path.StartsWithSegments(
            "/v1/billing/webhooks",
            StringComparison.OrdinalIgnoreCase);
        var hasAnyAuthHeader = isWebhookRequest
            || !string.IsNullOrWhiteSpace(authHeader)
            || !string.IsNullOrWhiteSpace(schoolKeyHeader)
            || !string.IsNullOrWhiteSpace(platformKeyHeader);

        if (hasAnyAuthHeader && state.IsInvalidAuthBlocked(ipKey, out var blockedRetrySeconds))
        {
            await WriteRateLimitedAsync(context, blockedRetrySeconds);
            return;
        }

        if (!string.IsNullOrWhiteSpace(authHeader))
        {
            if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var rawToken = authHeader["Bearer ".Length..].Trim();
                if (!DeviceTokenService.IsWellFormed(rawToken))
                {
                    if (state.RecordInvalidAuthAndCheckExceeded(ipKey, out var malformedRetrySeconds))
                    {
                        await WriteRateLimitedAsync(context, malformedRetrySeconds);
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(
                        new ApiErrorResponse(new ApiError("unauthorized", "Thiết bị chưa được xác thực.")),
                        context.RequestAborted);
                    return;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(schoolKeyHeader)
            && !SchoolAdminKeyGenerator.IsWellFormed(schoolKeyHeader))
        {
            if (state.RecordInvalidAuthAndCheckExceeded(ipKey, out var malformedSchoolRetrySeconds))
            {
                await WriteRateLimitedAsync(context, malformedSchoolRetrySeconds);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(
                new ApiErrorResponse(new ApiError("invalid_school_admin_key", "Khóa quản trị trường học không hợp lệ.")),
                context.RequestAborted);
            return;
        }

        await next(context);

        if (context.Items.ContainsKey(AuthFailedItemKey))
        {
            state.RecordInvalidAuthAndCheckExceeded(ipKey, out _);
        }
    }

    private static Task WriteRateLimitedAsync(HttpContext context, int retryAfterSeconds)
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return context.Response.WriteAsJsonAsync(
            new ApiErrorResponse(new ApiError(
                "rate_limited",
                "Quá nhiều yêu cầu. Vui lòng thử lại sau.")),
            context.RequestAborted);
    }
}
