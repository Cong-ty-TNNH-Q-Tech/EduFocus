using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using EduFocus.Cloud.Api.Options;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Push;

public sealed record PushStreamSendResult(Guid DeviceId, bool Success);

public sealed class PushStreamConnection
{
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private long _lastActivityUtcTicks;

    public PushStreamConnection(
        Guid deviceId,
        Guid familyId,
        WebSocket socket,
        DateTimeOffset? connectedAtUtc = null)
    {
        var now = connectedAtUtc ?? DateTimeOffset.UtcNow;
        DeviceId = deviceId;
        FamilyId = familyId;
        Socket = socket;
        ConnectedAtUtc = now;
        _lastActivityUtcTicks = now.UtcTicks;
    }

    public Guid DeviceId { get; }

    public Guid FamilyId { get; }

    public WebSocket Socket { get; }

    public DateTimeOffset ConnectedAtUtc { get; }

    public DateTimeOffset LastActivityAtUtc =>
        new(Interlocked.Read(ref _lastActivityUtcTicks), TimeSpan.Zero);

    public void Touch(DateTimeOffset nowUtc) =>
        Interlocked.Exchange(ref _lastActivityUtcTicks, nowUtc.UtcTicks);

    public async Task<bool> TrySendAsync(
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken)
    {
        var (success, _) = await TrySendWithDispositionAsync(payload, cancellationToken);
        return success;
    }

    internal async Task<(bool Success, bool ShouldEvict)> TrySendWithDispositionAsync(
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken)
    {
        if (Socket.State != WebSocketState.Open)
        {
            return (false, true);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return (false, false);
        }

        using var lockWaitCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lockWaitCts.CancelAfter(TimeSpan.FromSeconds(10));
        var acquired = false;
        try
        {
            await _sendLock.WaitAsync(lockWaitCts.Token);
            acquired = true;
            if (Socket.State != WebSocketState.Open)
            {
                return (false, true);
            }

            // Once the send lock is acquired, use a dedicated 10-second socket timeout
            // decoupled from the HTTP caller's RequestAborted token so an abrupt caller
            // disconnect never tears down a healthy mobile WebSocket connection (#210).
            using var sendTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await Socket.SendAsync(
                payload,
                WebSocketMessageType.Text,
                endOfMessage: true,
                sendTimeoutCts.Token);
            Touch(DateTimeOffset.UtcNow);
            return (true, false);
        }
        catch (OperationCanceledException) when (!acquired && cancellationToken.IsCancellationRequested)
        {
            return (false, false);
        }
        catch (OperationCanceledException)
        {
            return (false, true);
        }
        catch (Exception exception) when (
            exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            return (false, true);
        }
        finally
        {
            if (acquired)
            {
                _sendLock.Release();
            }
        }
    }

    public void Abort()
    {
        try
        {
            Socket.Abort();
        }
        catch
        {
        }
    }

    public async Task CloseAsync()
    {
        var acquired = false;
        try
        {
            if (Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _sendLock.WaitAsync(timeout.Token);
                acquired = true;
                if (Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    await Socket.CloseOutputAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "closed",
                        timeout.Token);
                }
            }
        }
        catch
        {
        }
        finally
        {
            if (acquired)
            {
                _sendLock.Release();
            }
        }
    }
}

public sealed class PushStreamRegistry
{
    public const int DefaultMaxConnectionsPerFamily = 8;
    public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromSeconds(180);

    private readonly ConcurrentDictionary<Guid, PushStreamConnection> _connections = new();
    private readonly object _familyGate = new();
    private readonly ILogger<PushStreamRegistry> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly int _maxConnectionsPerFamily;
    private readonly TimeSpan _idleTimeout;

    public PushStreamRegistry(
        ILogger<PushStreamRegistry> logger,
        IOptions<PushOptions>? options = null,
        TimeProvider? timeProvider = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
        var configuredMax = options?.Value.MaxWebSocketConnectionsPerFamily ?? DefaultMaxConnectionsPerFamily;
        _maxConnectionsPerFamily = Math.Clamp(configuredMax, 1, 64);
        var configuredIdleSeconds = options?.Value.WebSocketIdleTimeoutSeconds ?? (int)DefaultIdleTimeout.TotalSeconds;
        _idleTimeout = TimeSpan.FromSeconds(Math.Clamp(configuredIdleSeconds, 15, 86_400));
    }

    public int Count => _connections.Count;

    public int MaxConnectionsPerFamily => _maxConnectionsPerFamily;

    public TimeSpan IdleTimeout => _idleTimeout;

    public PushStreamConnection Register(Guid deviceId, Guid familyId, WebSocket socket)
    {
        var now = _timeProvider.GetUtcNow();
        var connection = new PushStreamConnection(deviceId, familyId, socket, now);
        var evicted = new List<PushStreamConnection>();

        lock (_familyGate)
        {
            foreach (var candidate in _connections.Values)
            {
                if (candidate.FamilyId != familyId)
                    continue;

                if (candidate.Socket.State is not (WebSocketState.Open or WebSocketState.Connecting)
                    || now - candidate.LastActivityAtUtc > _idleTimeout)
                {
                    if (_connections.TryRemove(candidate.DeviceId, out var stale))
                        evicted.Add(stale);
                }
            }

            if (_connections.TryGetValue(deviceId, out var existing))
            {
                _connections[deviceId] = connection;
                evicted.Add(existing);
            }
            else
            {
                var familyConnections = _connections.Values
                    .Where(c => c.FamilyId == familyId)
                    .OrderBy(c => c.ConnectedAtUtc)
                    .ToList();

                while (familyConnections.Count >= _maxConnectionsPerFamily)
                {
                    var oldest = familyConnections[0];
                    familyConnections.RemoveAt(0);
                    if (_connections.TryRemove(oldest.DeviceId, out var removed))
                        evicted.Add(removed);
                }

                _connections[deviceId] = connection;
            }
        }

        foreach (var stale in evicted)
        {
            stale.Abort();
            _logger.LogInformation(
                "Evicted previous or excess push stream connection for device {DeviceId}.",
                stale.DeviceId);
        }

        return connection;
    }

    public void Unregister(PushStreamConnection connection)
    {
        var collection = (ICollection<KeyValuePair<Guid, PushStreamConnection>>)_connections;
        collection.Remove(new KeyValuePair<Guid, PushStreamConnection>(
            connection.DeviceId,
            connection));
    }

    public void Disconnect(Guid deviceId)
    {
        if (_connections.TryRemove(deviceId, out var connection))
        {
            connection.Abort();
            _logger.LogInformation(
                "Push stream connection for device {DeviceId} was closed.",
                deviceId);
        }
    }

    public void DisconnectFamily(Guid familyId)
    {
        foreach (var connection in GetConnections(familyId))
        {
            Disconnect(connection.DeviceId);
        }
    }

    public IReadOnlyList<PushStreamConnection> GetConnections(Guid familyId)
    {
        var now = _timeProvider.GetUtcNow();
        var active = new List<PushStreamConnection>();

        foreach (var connection in _connections.Values)
        {
            if (connection.FamilyId != familyId)
                continue;

            if (connection.Socket.State is not (WebSocketState.Open or WebSocketState.Connecting)
                || now - connection.LastActivityAtUtc > _idleTimeout)
            {
                Unregister(connection);
                connection.Abort();
                continue;
            }

            active.Add(connection);
        }

        return active;
    }

    public async Task<IReadOnlyList<PushStreamSendResult>> SendAsync(
        Guid familyId,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken)
    {
        var connections = GetConnections(familyId);
        if (connections.Count == 0)
        {
            return [];
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(data);
        var tasks = connections
            .Select(async connection =>
            {
                var (success, shouldEvict) = await connection.TrySendWithDispositionAsync(payload, cancellationToken);
                if (shouldEvict)
                {
                    Unregister(connection);
                    connection.Abort();
                    _logger.LogInformation(
                        "Push stream connection for device {DeviceId} was removed.",
                        connection.DeviceId);
                }

                return new PushStreamSendResult(connection.DeviceId, success);
            })
            .ToArray();

        return await Task.WhenAll(tasks);
    }
}
