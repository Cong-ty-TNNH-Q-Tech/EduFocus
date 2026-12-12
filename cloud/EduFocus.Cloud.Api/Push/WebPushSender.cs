using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using EduFocus.Cloud.Api.Options;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Options;
using WebPushMessage = Lib.Net.Http.WebPush.PushMessage;

namespace EduFocus.Cloud.Api.Push;

public sealed record PushTarget(string Endpoint, string P256dh, string Auth);

public sealed record PushSendResult(
    string Endpoint,
    bool Success,
    bool EndpointInvalid,
    string? ErrorCode);

public interface IPushSender
{
    Task<IReadOnlyList<PushSendResult>> SendAsync(
        IReadOnlyList<PushTarget> targets,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken);
}

/// <summary>
/// Sends encrypted Web Push requests through the optional UnifiedPush endpoint supplied
/// by the phone's distributor. VAPID authentication is required; bounded concurrency,
/// per-endpoint timeouts, host allowlist and public-IP dial validation are enforced.
/// </summary>
public sealed class WebPushSender : IPushSender, IDisposable
{
    private const int TimeToLiveSeconds = 3600;

    private readonly HttpClient? _httpClient;
    private readonly PushServiceClient? _client;
    private readonly SemaphoreSlim? _concurrencyGate;
    private readonly ConcurrentVapidTokenCache _tokenCache = new();
    private readonly IReadOnlyList<string> _allowedHosts;
    private readonly TimeSpan _requestTimeout;
    private readonly string? _vapidPublicKey;
    private readonly string? _vapidPrivateKey;
    private readonly string? _vapidSubject;
    private readonly ILogger<WebPushSender> _logger;

    public WebPushSender(IOptions<PushOptions> options, ILogger<WebPushSender> logger)
    {
        var value = options.Value;
        _allowedHosts = value.AllowedEndpointHosts;
        _requestTimeout = TimeSpan.FromSeconds(Math.Clamp(value.RequestTimeoutSeconds, 2, 60));
        _logger = logger;

        if (!value.Enabled)
            return;

        try
        {
            _vapidPublicKey = value.VapidPublicKey!;
            _vapidPrivateKey = value.VapidPrivateKey!;
            _vapidSubject = value.VapidSubject!;
            _concurrencyGate = new SemaphoreSlim(
                Math.Clamp(value.MaxConcurrency, 1, 32),
                Math.Clamp(value.MaxConcurrency, 1, 32));

            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(Math.Min(5, _requestTimeout.TotalSeconds)),
                ConnectCallback = ConnectPublicEndpointAsync,
            };
            _httpClient = new HttpClient(handler)
            {
                // Enforce per-endpoint timeout via linked CancellationTokenSource in SendOneAsync.
                Timeout = Timeout.InfiniteTimeSpan,
            };
            _client = new PushServiceClient(_httpClient)
            {
                AutoRetryAfter = false,
                DefaultTimeToLive = TimeToLiveSeconds,
            };

            // Validate VAPID key material upfront at startup.
            _ = CreateVapidAuthentication();
        }
        catch (Exception exception)
        {
            _concurrencyGate?.Dispose();
            _concurrencyGate = null;
            _httpClient?.Dispose();
            _httpClient = null;
            logger.LogError(
                "Failed to initialize Web Push sender: {ErrorType}",
                exception.GetType().Name);
            throw;
        }
    }

    public void Dispose()
    {
        _concurrencyGate?.Dispose();
        _httpClient?.Dispose();
    }

    private VapidAuthentication CreateVapidAuthentication() =>
        new(_vapidPublicKey!, _vapidPrivateKey!)
        {
            Subject = _vapidSubject!,
            TokenCache = _tokenCache,
        };

    private static async ValueTask<Stream> ConnectPublicEndpointAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        var publicAddresses = addresses.Where(address => !IsDisallowedIpAddress(address)).ToArray();
        if (publicAddresses.Length == 0)
        {
            throw new HttpRequestException("Push destination resolved only to disallowed addresses.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
        };
        try
        {
            await socket.ConnectAsync(publicAddresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public static bool IsDisallowedIpAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0
                || b[0] == 10
                || b[0] == 127
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || b[0] >= 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal
                || address.IsIPv6Multicast
                || address.IsIPv6SiteLocal
                || address.Equals(IPAddress.IPv6Any)
                || address.Equals(IPAddress.IPv6None))
            {
                return true;
            }

            var b = address.GetAddressBytes();
            return (b[0] & 0xFE) == 0xFC;
        }

        return true;
    }

    public async Task<IReadOnlyList<PushSendResult>> SendAsync(
        IReadOnlyList<PushTarget> targets,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken)
    {
        if (_client is null || _concurrencyGate is null)
            throw new InvalidOperationException("Push is disabled.");

        if (targets.Count == 0)
            return [];

        var content = JsonSerializer.Serialize(data);
        if (targets.Count == 1)
        {
            return [await SendOneGatedAsync(targets[0], content, cancellationToken)];
        }

        var results = new PushSendResult[targets.Count];
        var tasks = new Task[targets.Count];
        for (var index = 0; index < targets.Count; index++)
        {
            var slot = index;
            var target = targets[index];
            tasks[slot] = Task.Run(async () =>
            {
                results[slot] = await SendOneGatedAsync(target, content, cancellationToken);
            }, cancellationToken);
        }

        await Task.WhenAll(tasks);
        return results;
    }

    private async Task<PushSendResult> SendOneGatedAsync(
        PushTarget target,
        string content,
        CancellationToken cancellationToken)
    {
        if (!PushEndpointValidator.IsEndpointAllowed(target.Endpoint, _allowedHosts))
        {
            return new PushSendResult(
                target.Endpoint,
                false,
                false,
                "endpoint_not_allowed");
        }

        await _concurrencyGate!.WaitAsync(cancellationToken);
        try
        {
            var subscription = new PushSubscription { Endpoint = target.Endpoint };
            subscription.SetKey(PushEncryptionKeyName.P256DH, target.P256dh);
            subscription.SetKey(PushEncryptionKeyName.Auth, target.Auth);

            using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            requestCts.CancelAfter(_requestTimeout);

            try
            {
                await _client!.RequestPushMessageDeliveryAsync(
                    subscription,
                    new WebPushMessage(content)
                    {
                        TimeToLive = TimeToLiveSeconds,
                        Urgency = PushMessageUrgency.Normal,
                    },
                    CreateVapidAuthentication(),
                    requestCts.Token);

                return new PushSendResult(target.Endpoint, true, false, null);
            }
            catch (PushServiceClientException exception)
            {
                var invalid = exception.StatusCode is HttpStatusCode.NotFound
                    or HttpStatusCode.Gone;
                return new PushSendResult(
                    target.Endpoint,
                    false,
                    invalid,
                    $"http_{(int)exception.StatusCode}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Web Push delivery timed out after {TimeoutSeconds}s.", _requestTimeout.TotalSeconds);
                return new PushSendResult(
                    target.Endpoint,
                    false,
                    false,
                    "push_timeout");
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    "Web Push delivery failed with {ErrorType}",
                    exception.GetType().Name);
                return new PushSendResult(
                    target.Endpoint,
                    false,
                    false,
                    "push_unavailable");
            }
        }
        finally
        {
            _concurrencyGate.Release();
        }
    }

    private sealed class ConcurrentVapidTokenCache : IVapidTokenCache
    {
        private readonly ConcurrentDictionary<string, CachedToken> _tokens = new(StringComparer.OrdinalIgnoreCase);

        public string? Get(string audience)
        {
            if (_tokens.TryGetValue(audience, out var entry))
            {
                if (DateTimeOffset.UtcNow < entry.ExpiresAtUtc)
                {
                    return entry.Token;
                }

                _tokens.TryRemove(audience, out _);
            }

            return null;
        }

        public void Put(string audience, DateTimeOffset expiration, string token) =>
            _tokens[audience] = new CachedToken(token, expiration.AddMinutes(-1));

        private readonly record struct CachedToken(string Token, DateTimeOffset ExpiresAtUtc);
    }
}
