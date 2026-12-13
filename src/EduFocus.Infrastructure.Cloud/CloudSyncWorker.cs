using System.Text;
using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.Infrastructure.Cloud;

/// <summary>
/// Drains the durable cloud outbox (issue #87). The worker polls every 60
/// seconds, wakes immediately when an event is enqueued, sends at most 50
/// events per batch and never lets a cloud failure reach Protection or the UI.
/// A rejected token pauses sending until the link is paired again.
/// </summary>
public sealed class CloudSyncWorker : ICloudOutboxNotifier, IDisposable
{
    public const string RePairMessage = "Cần ghép nối lại";

    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan PendingPairingPollInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LicenseRefreshInterval = TimeSpan.FromHours(24);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(60);

    private static readonly TimeSpan DefaultRateLimitDelay = TimeSpan.FromMinutes(1);

    // The relay rejects bodies over 64 KB. Keep a margin for the batch
    // envelope and the per-event metadata added by CloudSyncClient.
    private const int MaxBatchPayloadBytes = 48 * 1024;

    private readonly ICloudLinkRepository _links;
    private readonly ICloudOutboxRepository _outbox;
    private readonly ICloudSyncPort _sync;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ILicenseEntitlementUseCase? _licenseEntitlements;
    private readonly ICloudLinkUseCase? _cloudLinks;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _signal = new(0, 1);
    private readonly object _lifecycleLock = new();
    private readonly bool _allowInsecureDevelopmentEndpoints;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private DateTime? _authFailedAtUtc;
    private bool _failureAudited;
    private volatile bool _hasPendingPairing;
    private bool _disposed;

    public CloudSyncWorker(
        ICloudLinkRepository links,
        ICloudOutboxRepository outbox,
        ICloudSyncPort sync,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        bool? allowInsecureDevelopmentEndpoints = null,
        ILicenseEntitlementUseCase? licenseEntitlements = null,
        ICloudLinkUseCase? cloudLinks = null)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _licenseEntitlements = licenseEntitlements;
        _cloudLinks = cloudLinks;
        _allowInsecureDevelopmentEndpoints = allowInsecureDevelopmentEndpoints ??
#if DEBUG
            true;
#else
            false;
#endif
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_disposed || _cts is not null)
                return;

            var cts = new CancellationTokenSource();
            _cts = cts;
            _loopTask = Task.Run(() => RunLoopAsync(cts), CancellationToken.None);
        }
    }

    public void NotifyNewEvent()
    {
        if (Volatile.Read(ref _disposed))
            return;

        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // A pending wake-up already exists; the loop coalesces signals.
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>One pass over the due queue. Callers may invoke it directly in tests.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            return;

        try
        {
            await RunOnceLockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Stops background polling and attempts a bounded final drain of due outbox
    /// events before process exit. Safe to call multiple times or concurrently
    /// with <see cref="Dispose"/>.
    /// </summary>
    public async Task FlushAndStopAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            cts = _cts;
            loopTask = _loopTask;
            _cts = null;
            _loopTask = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        WakeSignalBestEffort();

        if (timeout <= TimeSpan.Zero)
        {
            if (loopTask is null)
                cts?.Dispose();
            return;
        }

        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budgetCts.CancelAfter(timeout);

        if (loopTask is not null)
        {
            try
            {
                await loopTask.WaitAsync(budgetCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                TryLogError("Cloud sync worker loop faulted during shutdown.", ex);
            }
        }
        else
        {
            cts?.Dispose();
        }

        var acquired = false;
        try
        {
            await _gate.WaitAsync(budgetCts.Token).ConfigureAwait(false);
            acquired = true;
            await RunOnceLockedAsync(budgetCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            TryLogError("Cloud sync worker final flush failed.", ex);
        }
        finally
        {
            if (acquired)
                _gate.Release();
        }
    }

    private async Task RunOnceLockedAsync(CancellationToken cancellationToken)
    {
        // Trim before the link check so a disabled or unlinked queue is
        // still bounded and years-old rows never linger indefinitely.
        var trimmed = await _outbox
            .TrimAsync(UtcNow(), CloudOutboxLimits.MaxPendingEvents, CloudOutboxLimits.MaxEventAge, cancellationToken)
            .ConfigureAwait(false);
        if (trimmed > 0)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud outbox removed {trimmed} oldest event(s) to stay within limits.");
        }

        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is { IsEnabled: true, IsLinked: false, PairingSessionId: not null }
            && !string.IsNullOrEmpty(link.DesktopToken)
            && _cloudLinks is not null)
        {
            try
            {
                _ = await _cloudLinks.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TryLogError("Background pending cloud pairing poll failed.", ex);
            }

            link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        }

        _hasPendingPairing = link is { IsEnabled: true, IsLinked: false, PairingSessionId: not null }
            && !string.IsNullOrEmpty(link.DesktopToken);

        if (link is null
            || !link.IsEnabled
            || !link.IsLinked
            || string.IsNullOrEmpty(link.DesktopToken))
        {
            return;
        }

        if (_authFailedAtUtc is { } pausedAt && link.UpdatedAtUtc <= pausedAt)
            return;

        if (!Uri.TryCreate(link.CloudBaseUrl, UriKind.Absolute, out var baseUrl)
            || !string.IsNullOrEmpty(baseUrl.UserInfo)
            || !CloudSyncClient.IsAllowedCloudEndpoint(baseUrl, _allowInsecureDevelopmentEndpoints))
        {
            await RecordLinkErrorAsync(link, "Địa chỉ cloud không hợp lệ.", cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (_licenseEntitlements is not null)
        {
            try
            {
                await _licenseEntitlements
                    .RefreshIfDueAsync(LicenseRefreshInterval, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TryLogError("Periodic Ed25519 license lease refresh failed.", ex);
            }
        }

        await DrainAsync(link, baseUrl, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            cts = _cts;
            loopTask = _loopTask;
            _cts = null;
            _loopTask = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            if (loopTask is null)
                cts.Dispose();
        }

        WakeSignalBestEffort();
    }

    private void WakeSignalBestEffort()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task RunLoopAsync(CancellationTokenSource cts)
    {
        var token = cts.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    TryLogError("Cloud sync worker pass failed.", ex);
                }

                try
                {
                    var waitInterval = _hasPendingPairing ? PendingPairingPollInterval : PollInterval;
                    await _signal.WaitAsync(waitInterval, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
            }
        }
        finally
        {
            cts.Dispose();
        }
    }

    private async Task DrainAsync(CloudLink link, Uri baseUrl, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            // Re-read the link between batches so a consent revocation or
            // unlink that lands mid-drain takes effect before the next send.
            var currentLink = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (currentLink is not { IsLinked: true }
                || currentLink.DesktopToken != link.DesktopToken)
            {
                return;
            }

            link = currentLink;

            var batch = await _outbox
                .GetDueAsync(UtcNow(), CloudOutboxLimits.BatchSize, cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                return;

            var validItems = new List<CloudOutboxEvent>(batch.Count);
            var events = new List<CloudSyncEvent>(batch.Count);
            var invalidIds = new List<Guid>();
            var blockedActivityIds = new List<Guid>();

            foreach (var item in batch)
            {
                if (CloudEventTypes.RequiresActivitySharing(item.Type)
                    && !link.HasActivitySharingConsent)
                {
                    blockedActivityIds.Add(item.Id);
                    continue;
                }

                if (TryToSyncEvent(item, out var syncEvent))
                {
                    validItems.Add(item);
                    events.Add(syncEvent!);
                }
                else
                {
                    invalidIds.Add(item.Id);
                }
            }

            if (blockedActivityIds.Count > 0)
            {
                await _outbox
                    .MarkFailedAsync(
                        blockedActivityIds,
                        UtcNow(),
                        "activity_sharing_disabled",
                        cancellationToken)
                    .ConfigureAwait(false);
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Discarded {blockedActivityIds.Count} queued activity event(s) after consent was revoked.");
            }

            if (invalidIds.Count > 0)
            {
                await _outbox
                    .MarkFailedAsync(invalidIds, UtcNow(), "invalid_payload", cancellationToken)
                    .ConfigureAwait(false);
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Marked {invalidIds.Count} malformed cloud outbox event(s) as failed.");
            }

            if (validItems.Count == 0)
            {
                if (batch.Count < CloudOutboxLimits.BatchSize)
                    return;

                continue;
            }

            IReadOnlyList<CloudOutboxEvent> pending = validItems;
            try
            {
                foreach (var chunk in ChunkByPayloadSize(validItems, events))
                {
                    pending = chunk.Items;
                    var result = await _sync
                        .SendEventsAsync(baseUrl, link.DesktopToken!, chunk.Events, cancellationToken)
                        .ConfigureAwait(false);

                    await ApplyResultsAsync(chunk.Items, result, cancellationToken).ConfigureAwait(false);
                    var syncedAt = UtcNow(link);
                    var recorded = await _links
                        .TryRecordSyncAsync(link.DesktopToken!, syncedAt, syncedAt, cancellationToken)
                        .ConfigureAwait(false);
                    if (!recorded)
                        return;

                    _authFailedAtUtc = null;
                    _failureAudited = false;
                    pending = [];
                }
            }
            catch (CloudSyncException ex)
            {
                await HandleFailureAsync(link, pending, ex, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (batch.Count < CloudOutboxLimits.BatchSize)
                return;
        }
    }

    private static IEnumerable<(IReadOnlyList<CloudOutboxEvent> Items, IReadOnlyList<CloudSyncEvent> Events)> ChunkByPayloadSize(
        IReadOnlyList<CloudOutboxEvent> items,
        IReadOnlyList<CloudSyncEvent> events)
    {
        var itemChunk = new List<CloudOutboxEvent>(items.Count);
        var eventChunk = new List<CloudSyncEvent>(events.Count);
        var bytes = 0;

        for (var index = 0; index < items.Count; index++)
        {
            var size = Encoding.UTF8.GetByteCount(items[index].PayloadJson) + 256;
            if (itemChunk.Count > 0 && bytes + size > MaxBatchPayloadBytes)
            {
                yield return (itemChunk, eventChunk);
                itemChunk = new List<CloudOutboxEvent>(items.Count);
                eventChunk = new List<CloudSyncEvent>(events.Count);
                bytes = 0;
            }

            itemChunk.Add(items[index]);
            eventChunk.Add(events[index]);
            bytes += size;
        }

        if (itemChunk.Count > 0)
            yield return (itemChunk, eventChunk);
    }

    private async Task ApplyResultsAsync(
        IReadOnlyList<CloudOutboxEvent> batch,
        CloudSyncBatchResult result,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        var byId = result.Results
            .GroupBy(item => item.ClientEventId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

        var sent = new List<Guid>();
        var missing = new List<CloudOutboxEvent>();

        foreach (var item in batch)
        {
            if (!byId.TryGetValue(item.ClientEventId, out var eventResult))
            {
                missing.Add(item);
                continue;
            }

            switch (eventResult.Outcome)
            {
                case CloudEventOutcome.Applied:
                case CloudEventOutcome.Duplicate:
                    sent.Add(item.Id);
                    break;

                case CloudEventOutcome.Rejected:
                    var reason = string.IsNullOrWhiteSpace(eventResult.Code)
                        ? eventResult.Message
                        : eventResult.Code;
                    await _outbox
                        .MarkFailedAsync([item.Id], now, reason, cancellationToken)
                        .ConfigureAwait(false);
                    _logger.Warning(
                        LogCategories.Cloud,
                        $"Cloud event rejected (type={item.Type}, code={reason ?? "rejected"}).");
                    break;
            }
        }

        if (sent.Count > 0)
            await _outbox.MarkSentAsync(sent, now, cancellationToken).ConfigureAwait(false);

        if (missing.Count > 0)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud sync response omitted {missing.Count} event(s); they stay queued for retry.");
            await ScheduleRetryAsync(missing, "missing_result", now, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task HandleFailureAsync(
        CloudLink link,
        IReadOnlyList<CloudOutboxEvent> batch,
        CloudSyncException exception,
        CancellationToken cancellationToken)
    {
        var now = UtcNow(link);

        if (exception.Code == CloudErrorCodes.Unauthorized || exception.StatusCode is 401 or 403)
        {
            await _links
                .TryRecordErrorAsync(link.DesktopToken!, RePairMessage, now, cancellationToken)
                .ConfigureAwait(false);
            _authFailedAtUtc = now;

            await AuditFailureOnceAsync(exception.Code, batch.Count, now, cancellationToken)
                .ConfigureAwait(false);
            _logger.Warning(
                LogCategories.Cloud,
                "Cloud sync stopped: the device token was rejected. Outbox kept; pairing required.");
            return;
        }

        if (exception.Code == CloudErrorCodes.RateLimited || exception.StatusCode == 429)
        {
            var delay = exception.RetryAfter is { } retryAfter && retryAfter > TimeSpan.Zero
                ? retryAfter
                : DefaultRateLimitDelay;
            if (delay > MaxBackoff)
                delay = MaxBackoff;
            await _outbox
                .ScheduleRetryAsync(
                    batch.Select(item => item.Id).ToList(),
                    now + delay,
                    CloudErrorCodes.RateLimited,
                    cancellationToken)
                .ConfigureAwait(false);

            await _links
                .TryRecordErrorAsync(
                    link.DesktopToken!,
                    "Máy chủ cloud đang giới hạn tần suất. Sẽ tự thử lại.",
                    now,
                    cancellationToken)
                .ConfigureAwait(false);
            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud sync rate limited; retrying after {delay.TotalSeconds:0} second(s).");
            return;
        }

        await ScheduleRetryAsync(batch, exception.Code, now, cancellationToken).ConfigureAwait(false);
        await _links
            .TryRecordErrorAsync(link.DesktopToken!, exception.Message, now, cancellationToken)
            .ConfigureAwait(false);
        await AuditFailureOnceAsync(exception.Code, batch.Count, now, cancellationToken)
            .ConfigureAwait(false);
        _logger.Warning(
            LogCategories.Cloud,
            $"Cloud sync failed ({exception.Code}); {batch.Count} event(s) kept for retry.");
    }

    private async Task ScheduleRetryAsync(
        IReadOnlyList<CloudOutboxEvent> items,
        string? reason,
        DateTime now,
        CancellationToken cancellationToken)
    {
        foreach (var group in items.GroupBy(item => BackoffFor(item.AttemptCount)))
        {
            await _outbox
                .ScheduleRetryAsync(
                    group.Select(item => item.Id).ToList(),
                    now + group.Key,
                    reason,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task AuditFailureOnceAsync(
        string code,
        int pending,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (_failureAudited)
            return;

        _failureAudited = true;

        try
        {
            var metadata = JsonSerializer.Serialize(new { code, pending });
            await _auditLogs
                .AddAsync(
                    AuditLog.Record(
                        AuditActor.System,
                        AuditEventType.CloudSyncFailed,
                        "Cloud sync failed; events stay queued for retry.",
                        now,
                        metadata,
                        _correlation.Current),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            TryLogError("Cloud sync failure audit could not be written.", ex);
        }
    }

    private async Task RecordLinkErrorAsync(CloudLink link, string message, CancellationToken cancellationToken)
    {
        await _links
            .TryRecordErrorAsync(link.DesktopToken!, message, UtcNow(link), cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool TryToSyncEvent(CloudOutboxEvent item, out CloudSyncEvent? syncEvent)
    {
        syncEvent = null;
        if (!CloudEventTypes.IsKnown(item.Type))
            return false;

        try
        {
            using var document = JsonDocument.Parse(item.PayloadJson);
            syncEvent = new CloudSyncEvent(
                item.ClientEventId,
                item.Type,
                new DateTimeOffset(DateTime.SpecifyKind(item.CreatedAtUtc, DateTimeKind.Utc)),
                document.RootElement.Clone());
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static TimeSpan BackoffFor(int attemptCount)
    {
        var minutes = Math.Min(MaxBackoff.TotalMinutes, Math.Pow(2, Math.Max(0, attemptCount)));
        return TimeSpan.FromMinutes(minutes);
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private DateTime UtcNow(CloudLink link)
    {
        var now = UtcNow();
        return now < link.UpdatedAtUtc ? link.UpdatedAtUtc : now;
    }

    private void TryLogError(string message, Exception ex)
    {
        try
        {
            _logger.Error(LogCategories.Cloud, message, ex);
        }
        catch
        {
            // Logging must never take the worker down.
        }
    }
}
