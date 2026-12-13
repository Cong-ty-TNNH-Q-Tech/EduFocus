using EduFocus.Domain.Activity;
using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;
using EduFocus.Domain.Protection;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Cloud;

namespace EduFocus.UseCases.Activity;

/// <summary>
/// Samples the foreground window for the active StudySession (UC07, issue #26).
/// Polling runs every second but a row is written at most once per sample
/// interval, and only after the foreground context has been stable for the
/// debounce period. Idle periods above the threshold produce a single sample.
/// Durations come from the monotonic clock and are capped per sample so sleep
/// or suspend cannot inflate category totals. Persistence writes the targeted
/// session counters before the sample row; database failures are logged and
/// retried on a later beat.
/// </summary>
public sealed class ActivityTrackingService : IActivityUseCase, IAsyncDisposable
{
    private const string SessionEndedMessage =
        "Activity sampling stopped because the study session is no longer active.";

    private const string WriteWarning =
        "Could not persist an activity sample; the next beat will retry.";

    private const string MonitoringPolicyWarning =
        "Could not read monitoring settings; coverage stays unknown for this session.";

    private readonly IActivitySampleRepository _samples;
    private readonly IStudySessionRepository _sessions;
    private readonly IAppSettingsRepository _settings;
    private readonly IBlockRuleRepository _rules;
    private readonly IForegroundActivityPort _foreground;
    private readonly IBrowserUrlProviderPort _urls;
    private readonly IMonotonicClockPort _clock;
    private readonly ISystemPowerEventPort _powerEvents;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ActivityTrackingOptions _options;
    private readonly IAttentionMonitorUseCase? _attentionMonitor;
    private readonly CloudActivityEventProducer? _activityEvents;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _sampleGate = new(1, 1);

    private CancellationTokenSource? _loopCts;
    private Task? _loop;
    private StudySessionId? _sessionId;
    private BlockRuleSet _ruleSnapshot = BlockRuleSet.Create([]);
    private volatile bool _monitoringEnabled;
    private volatile bool _monitorOnlyDuringClasses;
    private long _sampleIntervalTicks;
    private TimeSpan _lastSampleTick;
    private TimeSpan _lastPollTick;
    private string? _lastSampledKey;
    private DomainName? _lastDomain;
    private DateTime _lastSampleUtc;
    private string? _candidateKey;
    private TimeSpan _candidateSince;
    private bool _idleSampleWritten;
    private bool _foregroundFaultReported;
    private bool _urlFaultReported;
    private bool _sessionEnded;
    private bool _powerSubscribed;
    private int _powerResetRequested;
    private volatile bool _running;

    public ActivityTrackingService(
        IActivitySampleRepository samples,
        IStudySessionRepository sessions,
        IAppSettingsRepository settings,
        IBlockRuleRepository rules,
        IForegroundActivityPort foreground,
        IBrowserUrlProviderPort urls,
        IMonotonicClockPort clock,
        ISystemPowerEventPort powerEvents,
        IAppLogger logger,
        TimeProvider timeProvider,
        ActivityTrackingOptions options,
        IAttentionMonitorUseCase? attentionMonitor = null,
        CloudActivityEventProducer? activityEvents = null)
    {
        _samples = samples ?? throw new ArgumentNullException(nameof(samples));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _urls = urls ?? throw new ArgumentNullException(nameof(urls));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _powerEvents = powerEvents ?? throw new ArgumentNullException(nameof(powerEvents));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (options.PollInterval < TimeSpan.FromMilliseconds(10) ||
            options.PollInterval > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "PollInterval must be between 10 ms and 1 minute.");
        }

        if (options.SampleInterval < TimeSpan.FromSeconds(1) ||
            options.SampleInterval > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "SampleInterval must be between 1 second and 5 minutes.");
        }

        if (options.ForegroundDebounce < TimeSpan.Zero ||
            options.ForegroundDebounce > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "ForegroundDebounce must be between 0 and 1 minute.");
        }

        if (options.IdleThreshold < options.ForegroundDebounce ||
            options.IdleThreshold > TimeSpan.FromDays(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "IdleThreshold must be at least the debounce and at most 1 day.");
        }

        if (options.MaxSampleGap < options.SampleInterval ||
            options.MaxSampleGap > TimeSpan.FromDays(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MaxSampleGap must be at least the sample interval and at most 1 day.");
        }

        _options = options;
        _attentionMonitor = attentionMonitor;
        _activityEvents = activityEvents;
        _sampleIntervalTicks = options.SampleInterval.Ticks;
    }

    public bool IsRunning => _running;

    public async Task StartAsync(
        StudySessionId sessionId,
        CancellationToken cancellationToken = default)
    {
        if (sessionId.IsEmpty)
            throw new ArgumentException("A session id is required.", nameof(sessionId));

        var rules = await LoadRulesAsync(cancellationToken).ConfigureAwait(false);
        var policy = await LoadMonitoringPolicyAsync(cancellationToken).ConfigureAwait(false);

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);

            var now = UtcNow();

            _sessionId = sessionId;
            _activityEvents?.SessionStarted(sessionId);
            _ruleSnapshot = rules;
            _monitoringEnabled = policy.MonitoringEnabled;
            _monitorOnlyDuringClasses = policy.MonitorOnlyDuringClasses;
            Volatile.Write(ref _sampleIntervalTicks, policy.SampleInterval.Ticks);
            _lastSampleTick = _clock.GetTickCount();
            _lastSampleUtc = now;
            _candidateKey = null;
            _lastSampledKey = null;
            _lastDomain = null;
            _attentionMonitor?.SetOnlineClassState(false);
            _candidateSince = _lastSampleTick;
            _lastPollTick = _lastSampleTick;
            _lastSampledKey = null;
            _lastDomain = null;
            _attentionMonitor?.SetOnlineClassState(false);
            _idleSampleWritten = false;
            _foregroundFaultReported = false;
            _urlFaultReported = false;
            _sessionEnded = false;
            _running = true;

            Interlocked.Exchange(ref _powerResetRequested, 0);
            SubscribePowerEvents();

            var cts = new CancellationTokenSource();
            _loopCts = cts;
            _loop = Task.Run(() => LoopAsync(cts.Token), CancellationToken.None);

            _logger.Info(LogCategories.Session, "Activity sampling started.");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task RefreshSettingsAsync(CancellationToken cancellationToken = default)
    {
        if (!_running)
            return;

        try
        {
            var settings = await _settings.GetAsync(cancellationToken).ConfigureAwait(false);
            if (settings is not null)
            {
                _monitoringEnabled = settings.MonitoringEnabled;
                _monitorOnlyDuringClasses = settings.MonitorOnlyDuringClasses;
                Volatile.Write(ref _sampleIntervalTicks, ResolveSampleInterval(settings).Ticks);
            }

            var rules = await LoadRulesAsync(cancellationToken).ConfigureAwait(false);
            _ruleSnapshot = rules;

            _logger.Info(LogCategories.Session, "Monitoring settings and rules were refreshed for the active session.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Session,
                $"Could not refresh monitoring settings ({ex.GetType().Name}); keeping the previous values.");
        }
    }

    public async Task<bool> SampleOnceAsync(CancellationToken cancellationToken = default)
    {
        await _sampleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SampleCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sampleGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        _lifecycleGate.Dispose();
        _sampleGate.Dispose();
    }

    private async Task StopCoreAsync()
    {
        var wasRunning = _running;
        UnsubscribePowerEvents();
        var hadPowerReset = Interlocked.Exchange(ref _powerResetRequested, 0) == 1;

        var cts = _loopCts;
        var loop = _loop;
        _loopCts = null;
        _loop = null;

        cts?.Cancel();

        if (loop is not null)
        {
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _logger.Error(LogCategories.Session, "The activity loop stopped unexpectedly.", ex);
            }
        }

        cts?.Dispose();

        if (wasRunning && !hadPowerReset && _sessionId is not null && !_sessionEnded)
        {
            await FlushTrailingSecondsBestEffortAsync().ConfigureAwait(false);
        }

        _sessionId = null;
        _candidateKey = null;
        _idleSampleWritten = false;
        _sessionEnded = false;
        _monitoringEnabled = false;
        _monitorOnlyDuringClasses = false;
        Volatile.Write(ref _sampleIntervalTicks, _options.SampleInterval.Ticks);
        _lastSampledKey = null;
        _lastDomain = null;
        _attentionMonitor?.SetOnlineClassState(false);
        _running = false;
    }

    private async Task FlushTrailingSecondsBestEffortAsync()
    {
        await _sampleGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (_sessionId is not { } id || _sessionEnded)
                return;

            if (Interlocked.Exchange(ref _powerResetRequested, 0) == 1)
                return;

            var tick = _clock.GetTickCount();
            var elapsed = tick - _lastSampleTick;
            var pollGap = tick - _lastPollTick;
            if (pollGap > _options.MaxSampleGap)
                return;

            var duration = (int)Math.Min(
                Math.Floor(Math.Max(elapsed.TotalSeconds, 0)),
                Math.Floor(_options.MaxSampleGap.TotalSeconds));
            if (duration <= 0)
                return;

            var now = ClampNow(UtcNow());
            var snapshot = ReadForeground();
            var idleSeconds = Math.Max(snapshot?.IdleSeconds ?? 0, 0);
            var isIdle = idleSeconds >= _options.IdleThreshold.TotalSeconds;
            var idleForSample = isIdle ? Math.Min(idleSeconds, duration) : 0;
            var categorySeconds = isIdle ? 0 : duration - idleForSample;

            var url = isIdle ? null : ReadUrl(snapshot);
            var domain = UrlSanitizer.DeriveDomain(url);
            var isOnlineClass = !isIdle && OnlineClassDetector.IsOnlineClass(
                domain,
                snapshot?.ProcessName,
                snapshot?.WindowTitle ?? string.Empty);

            var category = ActivityClassifier.Classify(
                _ruleSnapshot,
                domain,
                snapshot?.ProcessName,
                isOnlineClass,
                now);
            if (!isIdle && snapshot is not null && category != ActivityCategory.Distraction)
                category = ActivityCategory.Study;

            var monitoringEligibleSeconds = MonitoringEligibility.IsEligible(
                _monitoringEnabled,
                _monitorOnlyDuringClasses,
                isOnlineClass)
                ? duration
                : 0;

            var counted = await _sessions
                .AddActivitySecondsAsync(
                    id,
                    category,
                    categorySeconds,
                    idleForSample,
                    isOnlineClass ? categorySeconds : 0,
                    monitoringEligibleSeconds,
                    now,
                    CancellationToken.None)
                .ConfigureAwait(false);
            if (!counted)
                return;

            if (!isIdle || !_idleSampleWritten)
            {
                var sample = ActivitySample.Capture(
                    id,
                    now,
                    duration,
                    category,
                    isForeground: snapshot is not null,
                    isOnlineClass,
                    idleForSample,
                    snapshot?.AppName,
                    snapshot?.ProcessName,
                    snapshot?.WindowTitle,
                    url,
                    url is null ? UrlSource.None : UrlSource.UIA);
                await _samples.AddAsync(sample, CancellationToken.None).ConfigureAwait(false);
            }

            _lastSampleTick = tick;
            _lastSampleUtc = now;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Session,
                $"Could not flush trailing activity seconds on session stop ({ex.GetType().Name}).");
        }
        finally
        {
            _sampleGate.Release();
        }
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(_options.PollInterval);

            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    await SampleOnceAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error(LogCategories.Session, "Activity sampling beat faulted.", ex);
                }

                if (_sessionEnded)
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Session, "The activity loop stopped unexpectedly.", ex);
        }
        finally
        {
            _running = false;
        }
    }

    private async Task<bool> SampleCoreAsync(CancellationToken cancellationToken)
    {
        var sessionId = _sessionId;
        if (sessionId is not { } id || _sessionEnded)
            return false;

        var tick = _clock.GetTickCount();
        var elapsed = tick - _lastSampleTick;
        var pollGap = tick - _lastPollTick;
        _lastPollTick = tick;
        var now = ClampNow(UtcNow());

        if (Interlocked.Exchange(ref _powerResetRequested, 0) == 1)
        {
            // Suspend/resume or lock/unlock: restart the cadence at the resumed
            // instant so the away gap is never sampled.
            _lastSampleTick = tick;
            _lastSampleUtc = now;
            _candidateKey = null;
            _lastSampledKey = null;
            _lastDomain = null;
            _attentionMonitor?.SetOnlineClassState(false);
            _idleSampleWritten = false;
            return false;
        }

        var snapshot = ReadForeground();

        var idleSeconds = Math.Max(snapshot?.IdleSeconds ?? 0, 0);
        var isIdle = idleSeconds >= _options.IdleThreshold.TotalSeconds;

        if (!isIdle)
            _idleSampleWritten = false;

        UpdateCandidate(tick, snapshot);

        var knownDomain = string.Equals(_candidateKey, _lastSampledKey, StringComparison.Ordinal)
            ? _lastDomain
            : null;
        var pollOnlineClass = !isIdle && OnlineClassDetector.IsOnlineClass(
            knownDomain,
            snapshot?.ProcessName,
            snapshot?.WindowTitle ?? string.Empty);
        _attentionMonitor?.SetOnlineClassState(pollOnlineClass);

        if (pollGap > _options.MaxSampleGap)
        {
            // The power-event port misses events on some machines; a gap this
            // large is a suspend/stall, so no category time is attributed to it.
            _lastSampleTick = tick;
            _lastSampleUtc = now;
            _idleSampleWritten = false;
            return false;
        }

        var sampleInterval = TimeSpan.FromTicks(Volatile.Read(ref _sampleIntervalTicks));
        if (elapsed < sampleInterval)
            return false;

        if (isIdle)
        {
            if (_idleSampleWritten)
            {
                // Suppress the cadence entirely while the same idle period
                // lasts so a long absence cannot create duplicate rows.
                if (elapsed >= _options.MaxSampleGap)
                {
                    var idleChunk = (int)Math.Min(
                        Math.Floor(Math.Max(elapsed.TotalSeconds, 0)),
                        Math.Floor(_options.MaxSampleGap.TotalSeconds));
                    var eligibleIdleSeconds = MonitoringEligibility.IsEligible(
                        _monitoringEnabled,
                        _monitorOnlyDuringClasses,
                        isOnlineClass: false)
                        ? idleChunk
                        : 0;
                    try
                    {
                        var written = await _sessions.AddActivitySecondsAsync(
                            id,
                            ActivityCategory.Neutral,
                            categorySeconds: 0,
                            idleSeconds: idleChunk,
                            onlineClassSeconds: 0,
                            monitoringEligibleSeconds: eligibleIdleSeconds,
                            now,
                            cancellationToken).ConfigureAwait(false);
                        if (!written)
                        {
                            _logger.Warning(
                                LogCategories.Session,
                                "Activity tracking stopped because the study session is no longer active.");
                            Volatile.Write(ref _sessionEnded, true);
                            return true;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warning(
                            LogCategories.Session,
                            $"Could not record long-idle activity seconds ({ex.GetType().Name}).");
                    }

                    _lastSampleTick = tick;
                    _lastSampleUtc = now;
                }
                return false;
            }
        }
        else if (tick - _candidateSince < _options.ForegroundDebounce && elapsed < _options.MaxSampleGap)
        {
            return false;
        }

        var duration = (int)Math.Min(
            Math.Floor(Math.Max(elapsed.TotalSeconds, 0)),
            Math.Floor(_options.MaxSampleGap.TotalSeconds));

        var idleForSample = isIdle ? Math.Min(idleSeconds, duration) : 0;
        var categorySeconds = isIdle ? 0 : duration - idleForSample;

        var url = isIdle ? null : ReadUrl(snapshot);
        var domain = UrlSanitizer.DeriveDomain(url);
        _lastSampledKey = _candidateKey;
        _lastDomain = domain;
        // An idle foreground window is not an active class: the student may have
        // left Meet/Teams open, so the overlay must not claim class time.
        var isOnlineClass = !isIdle && OnlineClassDetector.IsOnlineClass(
            domain,
            snapshot?.ProcessName,
            snapshot?.WindowTitle ?? string.Empty);
        _attentionMonitor?.SetOnlineClassState(isOnlineClass);
        var category = ActivityClassifier.Classify(
            _ruleSnapshot,
            domain,
            snapshot?.ProcessName,
            isOnlineClass,
            now);

        // Activity tracking only runs while protection is enabled. Count any
        // active, non-blocked foreground as study time; blocked contexts stay
        // distraction and idle time is excluded above. A missing snapshot means
        // the foreground read failed, so it stays Unknown instead of crediting
        // study time blindly.
        if (!isIdle && snapshot is not null && category != ActivityCategory.Distraction)
            category = ActivityCategory.Study;

        // Coverage measures expected monitoring time, not active input: an
        // idle window is still eligible unless monitoring is limited to
        // online classes. The duration already excludes suspend gaps.
        var monitoringEligibleSeconds = MonitoringEligibility.IsEligible(
            _monitoringEnabled,
            _monitorOnlyDuringClasses,
            isOnlineClass)
            ? duration
            : 0;

        ActivitySample sample;
        try
        {
            sample = ActivitySample.Capture(
                id,
                now,
                duration,
                category,
                isForeground: snapshot is not null,
                isOnlineClass,
                idleForSample,
                snapshot?.AppName,
                snapshot?.ProcessName,
                snapshot?.WindowTitle,
                url,
                url is null ? UrlSource.None : UrlSource.UIA);
        }
        catch (ArgumentException ex)
        {
            _logger.Warning(
                LogCategories.Session,
                $"Could not build an activity sample ({ex.GetType().Name}).");
            _lastSampleTick = tick;
            _lastSampleUtc = now;
            return false;
        }

        bool counted;
        try
        {
            counted = await _sessions
                .AddActivitySecondsAsync(
                    id,
                    category,
                    categorySeconds,
                    idleForSample,
                    isOnlineClass ? categorySeconds : 0,
                    monitoringEligibleSeconds,
                    now,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Session,
                $"{WriteWarning} ({ex.GetType().Name})");
            _lastSampleTick = tick;
            _lastSampleUtc = now;
            return false;
        }

        if (!counted)
        {
            _logger.Warning(LogCategories.Session, SessionEndedMessage);
            _sessionEnded = true;
            _sessionId = null;
            return false;
        }

        try
        {
            await _samples.AddAsync(sample, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The counters already advanced; retrying the whole sample would
            // double-count that window, so only the row is lost.
            _logger.Error(LogCategories.Session, "Could not store an activity sample.", ex);
        }

        _lastSampleTick = tick;
        _lastSampleUtc = now;

        if (isIdle)
            _idleSampleWritten = true;

        if (!isIdle && snapshot is not null && _activityEvents is not null)
        {
            try
            {
                await _activityEvents
                    .TryPublishAsync(
                        id,
                        snapshot.AppName,
                        domain,
                        category,
                        now,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not publish the activity event ({ex.GetType().Name}).");
            }
        }

        return true;
    }

    private ForegroundActivitySnapshot? ReadForeground()
    {
        try
        {
            var snapshot = _foreground.GetForegroundActivity();
            _foregroundFaultReported = false;
            return snapshot;
        }
        catch (Exception ex)
        {
            if (!_foregroundFaultReported)
            {
                _logger.Warning(
                    LogCategories.Session,
                    $"Foreground activity is unavailable ({ex.GetType().Name}).");
                _foregroundFaultReported = true;
            }

            return null;
        }
    }

    private string? ReadUrl(ForegroundActivitySnapshot? snapshot)
    {
        if (snapshot is null)
            return null;

        try
        {
            var url = UrlSanitizer.Sanitize(_urls.TryGetActiveUrl(snapshot));
            _urlFaultReported = false;
            return url;
        }
        catch (Exception ex)
        {
            if (!_urlFaultReported)
            {
                _logger.Warning(
                    LogCategories.Session,
                    $"Browser URL detection is unavailable ({ex.GetType().Name}).");
                _urlFaultReported = true;
            }

            return null;
        }
    }

    private void UpdateCandidate(TimeSpan tick, ForegroundActivitySnapshot? snapshot)
    {
        var key = BuildCandidateKey(snapshot);

        if (string.Equals(key, _candidateKey, StringComparison.Ordinal))
            return;

        _candidateKey = key;
        _candidateSince = tick;
    }

    private static string BuildCandidateKey(ForegroundActivitySnapshot? snapshot)
    {
        if (snapshot is null)
            return "\u0000";

        return string.Concat(
            snapshot.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "\u0001",
            snapshot.ProcessName ?? string.Empty,
            "\u0001",
            snapshot.WindowTitle ?? string.Empty);
    }

    private DateTime ClampNow(DateTime now) =>
        now < _lastSampleUtc ? _lastSampleUtc : now;

    private async Task<BlockRuleSet> LoadRulesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var rules = await _rules.ListAsync(cancellationToken).ConfigureAwait(false);
            return BlockRuleSet.Create(rules);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Session,
                $"Could not load block rules for activity classification ({ex.GetType().Name}).");
            return BlockRuleSet.Create([]);
        }
    }

    private async Task<(bool MonitoringEnabled, bool MonitorOnlyDuringClasses, TimeSpan SampleInterval)>
        LoadMonitoringPolicyAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _settings.GetAsync(cancellationToken).ConfigureAwait(false);

            if (settings is null)
                return (
                    MonitoringEnabled: false,
                    MonitorOnlyDuringClasses: false,
                    SampleInterval: _options.SampleInterval);

            return (
                settings.MonitoringEnabled,
                settings.MonitorOnlyDuringClasses,
                ResolveSampleInterval(settings));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Without the policy the denominator cannot be trusted, so leave
            // coverage unknown instead of guessing it.
            _logger.Warning(
                LogCategories.Attention,
                $"{MonitoringPolicyWarning} ({ex.GetType().Name})");
            return (
                MonitoringEnabled: false,
                MonitorOnlyDuringClasses: false,
                SampleInterval: _options.SampleInterval);
        }
    }

    private static TimeSpan ResolveSampleInterval(AppSettings settings) =>
        TimeSpan.FromSeconds(Math.Clamp(settings.SampleIntervalSeconds, 1, 3600));

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private void SubscribePowerEvents()
    {
        if (_powerSubscribed)
            return;

        _powerEvents.Suspended += OnPowerChanged;
        _powerEvents.Resumed += OnPowerChanged;
        _powerSubscribed = true;
    }

    private void UnsubscribePowerEvents()
    {
        if (!_powerSubscribed)
            return;

        _powerEvents.Suspended -= OnPowerChanged;
        _powerEvents.Resumed -= OnPowerChanged;
        _powerSubscribed = false;
    }

    private void OnPowerChanged(object? sender, EventArgs e) =>
        Interlocked.Exchange(ref _powerResetRequested, 1);
}
