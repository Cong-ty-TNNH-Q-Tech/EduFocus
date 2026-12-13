using System.Threading.Channels;
using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Attention;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Attention;

/// <summary>
/// Turns attention samples into stable states and event intervals (UC08,
/// issue #32). Samples are serialized through a channel so classification,
/// event changes and counter updates never race with each other. Events open
/// only when the smoothed state changes; camera failures are recorded
/// immediately and never enter the attention denominator.
/// </summary>
public sealed class AttentionMonitorService : IAttentionMonitorUseCase, IAsyncDisposable
{
    private const string WriteWarning =
        "Could not persist attention time; the next sample will retry.";

    private const string SessionEndedMessage =
        "Attention monitoring stopped because the study session is no longer active.";

    private readonly IAttentionEventRepository _events;
    private readonly IStudySessionRepository _sessions;
    private readonly IAttentionPipelineUseCase _pipeline;
    private readonly IAppSettingsRepository _settings;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IReadOnlyList<IAttentionStateObserver> _observers;
    private readonly AttentionMonitoringOptions _options;
    private readonly AttentionThresholds _baseThresholds;
    private volatile AttentionThresholds _activeThresholds;
    private readonly FatigueWindowTracker _fallbackFatigueTracker = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _pipelineSyncGate = new(1, 1);

    private Channel<WorkItem>? _queue;
    private Task? _writer;
    private StudySessionId? _sessionId;
    private AttentionStateMachine? _machine;
    private AttentionStateWindow? _window;
    private AttentionEvent? _openEvent;
    private AttentionState? _persistedState;
    private DateTimeOffset? _lastSampleAt;
    private FaceObservation? _lastObservation;
    private double _pendingSeconds;
    private bool _writeFaultReported;
    private volatile bool _running;
    private volatile bool _monitoringEnabled = true;
    private volatile bool _monitorOnlyDuringClasses;
    private volatile bool _isOnlineClass;
    private int _sessionEnded;

    public AttentionMonitorService(
        IAttentionEventRepository events,
        IStudySessionRepository sessions,
        IAttentionPipelineUseCase pipeline,
        IAppSettingsRepository settings,
        IAppLogger logger,
        TimeProvider timeProvider,
        AttentionMonitoringOptions options,
        AttentionThresholds thresholds)
        : this(events, sessions, pipeline, settings, logger, timeProvider, options, thresholds, [])
    {
    }

    /// <summary>
    /// Observers see the stable state after each processed sample (a null state
    /// when monitoring pauses or stops). They are best-effort: a failing
    /// observer never changes sampling, counting or transitions.
    /// </summary>
    public AttentionMonitorService(
        IAttentionEventRepository events,
        IStudySessionRepository sessions,
        IAttentionPipelineUseCase pipeline,
        IAppSettingsRepository settings,
        IAppLogger logger,
        TimeProvider timeProvider,
        AttentionMonitoringOptions options,
        AttentionThresholds thresholds,
        IEnumerable<IAttentionStateObserver> observers)
    {
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _observers = observers?.ToArray() ?? throw new ArgumentNullException(nameof(observers));
        _baseThresholds = thresholds ?? throw new ArgumentNullException(nameof(thresholds));
        _activeThresholds = _baseThresholds;

        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (options.WindowDuration < TimeSpan.FromSeconds(5) ||
            options.WindowDuration > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "WindowDuration must be between 5 and 10 seconds.");
        }

        if (options.MinimumWindowSamples < 2 ||
            options.MinimumWindowSamples > options.WindowDuration.TotalSeconds * 4)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MinimumWindowSamples must be at least 2 and fit inside the window.");
        }

        if (options.MajorityShare is < 0.5 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MajorityShare must be between 0.5 and 1.");
        }

        if (options.MaxSampleGap < TimeSpan.FromSeconds(1) ||
            options.MaxSampleGap > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MaxSampleGap must be between 1 second and 1 minute.");
        }

        _options = options;
    }

    public bool IsRunning => _running;

    public bool IsSamplingEligible =>
        _running && MonitoringEligibility.IsEligible(_monitoringEnabled, _monitorOnlyDuringClasses, _isOnlineClass);

    public bool IsYawnDetectionEnabled => _activeThresholds.EnableYawnDetection;

    public AttentionState? CurrentState => _machine?.CurrentState;

    public async Task StartAsync(
        StudySessionId sessionId,
        CancellationToken cancellationToken = default)
    {
        if (sessionId.IsEmpty)
            throw new ArgumentException("A session id is required.", nameof(sessionId));

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);

            var (thresholds, monitoringEnabled, monitorOnlyDuringClasses) = await LoadPolicyAsync(cancellationToken).ConfigureAwait(false);
            _monitoringEnabled = monitoringEnabled;
            _monitorOnlyDuringClasses = monitorOnlyDuringClasses;


            _sessionId = sessionId;
            _activeThresholds = thresholds;
            _pipeline.UpdateThresholds(thresholds);
            _fallbackFatigueTracker.Reset();
            _machine = new AttentionStateMachine(thresholds);
            _window = new AttentionStateWindow(
                _options.WindowDuration,
                _options.MinimumWindowSamples,
                _options.MajorityShare);
            _openEvent = null;
            _persistedState = null;
            _lastSampleAt = null;
            _pendingSeconds = 0;
            _writeFaultReported = false;

            Interlocked.Exchange(ref _sessionEnded, 0);

            var queue = Channel.CreateUnbounded<WorkItem>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            _queue = queue;
            _writer = Task.Run(() => WriteLoopAsync(queue.Reader), CancellationToken.None);
            _running = true;
            _pipeline.SampleProduced += OnSampleProduced;

            _logger.Info(LogCategories.Attention, "Attention monitoring started.");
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
            var (thresholds, monitoringEnabled, monitorOnlyDuringClasses) = await LoadPolicyAsync(cancellationToken).ConfigureAwait(false);
            _monitoringEnabled = monitoringEnabled;
            _monitorOnlyDuringClasses = monitorOnlyDuringClasses;

            _activeThresholds = thresholds;
            _pipeline.UpdateThresholds(thresholds);
            _machine?.UpdateThresholds(thresholds);
            var eligible = MonitoringEligibility.IsEligible(_monitoringEnabled, _monitorOnlyDuringClasses, _isOnlineClass);
            if (!eligible && _pipeline.IsRunning)
                await SyncPipelineForEligibilityAsync(false).ConfigureAwait(false);
            else if (eligible && !_pipeline.IsRunning)
                await SyncPipelineForEligibilityAsync(true).ConfigureAwait(false);
            _logger.Info(LogCategories.Attention, "Attention thresholds were refreshed for the active session.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Could not refresh attention thresholds ({ex.GetType().Name}); keeping previous values.");
        }
    }

    public async Task<bool> ProcessAsync(
        AttentionSample sample,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sample);

        var queue = _queue;
        if (queue is null || !_running || Volatile.Read(ref _sessionEnded) == 1)
            return false;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = new WorkItem(sample, completion);

        if (!queue.Writer.TryWrite(item))
            return false;

        return await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        _lifecycleGate.Dispose();
        _pipelineSyncGate.Dispose();
    }

    private async Task StopCoreAsync()
    {
        var wasRunning = _running;
        _running = false;
        _pipeline.SampleProduced -= OnSampleProduced;

        var queue = _queue;
        var writer = _writer;
        _queue = null;
        _writer = null;

        var drained = true;
        if (queue is not null)
        {
            queue.Writer.TryComplete();

            if (writer is not null)
            {
                try
                {
                    await writer.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    drained = false;
                    _logger.Warning(LogCategories.Attention, "Attention writer did not stop in time.");
                }
                catch (Exception ex)
                {
                    _logger.Error(LogCategories.Attention, "The attention writer faulted.", ex);
                }
            }
        }

        if (drained)
            await CloseOpenEventAsync(_lastSampleAt ?? _timeProvider.GetUtcNow()).ConfigureAwait(false);

        _sessionId = null;
        _machine = null;
        _window = null;
        _activeThresholds = _baseThresholds;
        _openEvent = null;
        _persistedState = null;
        _lastSampleAt = null;
        _pendingSeconds = 0;
        _writeFaultReported = false;

        Interlocked.Exchange(ref _sessionEnded, 0);

        _isOnlineClass = false;
        await NotifyObserversAsync(null, _timeProvider.GetUtcNow()).ConfigureAwait(false);

        if (wasRunning)
            _logger.Info(LogCategories.Attention, "Attention monitoring stopped.");
    }

    private async Task WriteLoopAsync(ChannelReader<WorkItem> reader)
    {
        await foreach (var item in reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                var result = await ProcessCoreAsync(item.Sample, CancellationToken.None)
                    .ConfigureAwait(false);
                item.Completion?.TrySetResult(result);
            }
            catch (OperationCanceledException)
            {
                item.Completion?.TrySetCanceled();
            }
            catch (Exception ex)
            {
                _logger.Error(LogCategories.Attention, "Attention sample processing failed.", ex);
                item.Completion?.TrySetException(ex);
            }
        }
    }

    private async Task<bool> ProcessCoreAsync(AttentionSample sample, CancellationToken cancellationToken)
    {
        var sessionId = _sessionId;
        var machine = _machine;
        var window = _window;

        if (sessionId is not { } id || machine is null || window is null || !_running)
            return false;

        var sampledAt = sample.SampledAtUtc;

        if (!MonitoringEligibility.IsEligible(_monitoringEnabled, _monitorOnlyDuringClasses, _isOnlineClass))
        {
            if (_openEvent is not null)
                await CloseOpenEventAsync(sampledAt).ConfigureAwait(false);

            _persistedState = null;
            _pendingSeconds = 0;
            _lastSampleAt = sampledAt;
            window.Reset();
            machine.ResetCandidate();
            await NotifyObserversAsync(null, sampledAt).ConfigureAwait(false);

            if (_pipeline.IsRunning)
                await SyncPipelineForEligibilityAsync(false).ConfigureAwait(false);

            return false;
        }

        if (_lastSampleAt is { } last && sampledAt - last > _options.MaxSampleGap)
        {
            await CloseOpenEventAsync(last).ConfigureAwait(false);
            _persistedState = null;
            _pendingSeconds = 0;
            window.Reset();
            machine.ResetCandidate();
            await NotifyObserversAsync(null, sampledAt).ConfigureAwait(false);
        }

        if (sample.CameraFailure != CameraFailureKind.None)
        {
            window.Reset();
            var camera = new AttentionClassification(
                RawAttentionState.CameraUnavailable,
                Confidence: 0,
                $"camera-{sample.CameraFailure}");

            return await ApplyClassificationAsync(id, machine, camera, sampledAt, cancellationToken)
                .ConfigureAwait(false);
        }

        if (sample.Observation is not { } observation)
        {
            // Inference failed: the camera is healthy but this tick is not
            // evidence of absence, so nothing is counted or transitioned.
            _lastSampleAt = sampledAt;
            _pendingSeconds = 0;
            return false;
        }

        var temporal = sample.Temporal;
        if (temporal is null && (observation.EyeAspectRatio.HasValue || observation.MouthAspectRatio.HasValue))
        {
            temporal = _fallbackFatigueTracker.Evaluate(observation, sampledAt, _activeThresholds);
        }

        _lastObservation = observation;
        if (_activeThresholds.EnableYawnDetection && temporal?.CompletedYawn is not null)
        {
            try
            {
                await _sessions.IncrementYawnCountAsync(id, sampledAt.UtcDateTime, 1, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(LogCategories.Attention, $"Could not persist yawn count increment ({ex.GetType().Name}).");
            }
        }

        var classification = AttentionClassifier.Classify(observation, sample.Luminance, _activeThresholds, temporal);
        var smoothed = window.Observe(classification, sampledAt);

        if (smoothed is null)
        {
            var current = machine.CurrentState;
            if (current is null)
            {
                _lastSampleAt = sampledAt;
                return false;
            }

            var seconds = TakeElapsedSeconds(sampledAt);
            var counted = await AddSecondsAsync(
                id,
                current.Value,
                seconds,
                ConfidenceFor(current.Value, classification),
                sampledAt,
                cancellationToken).ConfigureAwait(false);

            if (!counted)
                await HandleSessionEndedAsync(sampledAt).ConfigureAwait(false);
            else
                await NotifyObserversAsync(current.Value, sampledAt, machine.CurrentReason).ConfigureAwait(false);

            return counted;
        }

        return await ApplyClassificationAsync(id, machine, smoothed, sampledAt, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<bool> ApplyClassificationAsync(
        StudySessionId sessionId,
        AttentionStateMachine machine,
        AttentionClassification classification,
        DateTimeOffset sampledAt,
        CancellationToken cancellationToken)
    {
        machine.Update(classification, sampledAt);
        var state = machine.CurrentState;

        if (state is null)
        {
            _lastSampleAt = sampledAt;
            return false;
        }

        var seconds = TakeElapsedSeconds(sampledAt);
        var confidence = ConfidenceFor(state.Value, classification);

        var counted = await AddSecondsAsync(
            sessionId,
            state.Value,
            seconds,
            confidence,
            sampledAt,
            cancellationToken).ConfigureAwait(false);

        if (!counted)
        {
            await HandleSessionEndedAsync(sampledAt).ConfigureAwait(false);
            return false;
        }

        if (seconds > 0
            && state.Value == AttentionState.Distracted
            && classification.Reason is AttentionReasons.GazeOffScreenHorizontal or AttentionReasons.GazeDownOffScreen)
        {
            try
            {
                await _sessions.AddGazeDistractedSecondsAsync(sessionId, seconds, sampledAt.UtcDateTime, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(LogCategories.Attention, $"Could not persist gaze distraction seconds ({ex.GetType().Name}).");
            }
        }

        await NotifyObserversAsync(state.Value, sampledAt, machine.CurrentReason ?? classification.Reason).ConfigureAwait(false);

        if (state != _persistedState)
            return await TryTransitionAsync(sessionId, state.Value, classification, sampledAt)
                .ConfigureAwait(false);

        return true;
    }

    private async Task<bool> AddSecondsAsync(
        StudySessionId sessionId,
        AttentionState state,
        int seconds,
        double? confidence,
        DateTimeOffset sampledAt,
        CancellationToken cancellationToken)
    {
        if (seconds <= 0)
            return true;

        try
        {
            var counted = await _sessions
                .AddAttentionSecondsAsync(
                    sessionId,
                    state,
                    seconds,
                    confidence,
                    sampledAt.UtcDateTime,
                    cancellationToken)
                .ConfigureAwait(false);

            _writeFaultReported = false;

            return counted;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (!_writeFaultReported)
            {
                _writeFaultReported = true;
                _logger.Warning(
                    LogCategories.Attention,
                    $"{WriteWarning} ({ex.GetType().Name})");
            }

            // The tick is lost rather than double counted; transitions still
            // proceed so the event timeline stays accurate.
            return true;
        }
    }

    private async Task<bool> TryTransitionAsync(
        StudySessionId sessionId,
        AttentionState state,
        AttentionClassification classification,
        DateTimeOffset sampledAt)
    {
        if (_openEvent is not null)
        {
            try
            {
                if (_openEvent.IsOpen)
                {
                    var closeAt = sampledAt.UtcDateTime < _openEvent.StartedAtUtc
                        ? _openEvent.StartedAtUtc
                        : sampledAt.UtcDateTime;

                    _openEvent.Close(closeAt);
                }

                await _events.UpdateAsync(_openEvent, CancellationToken.None).ConfigureAwait(false);
                _openEvent = null;
            }
            catch (Exception ex)
            {
                _logger.Error(LogCategories.Attention, "Could not close an attention event.", ex);
                return false;
            }
        }

        try
        {
            var obs = state == AttentionState.CameraUnavailable ? null : _lastObservation;
            double? gazeOffset = obs is { GazeReliable: true, GazeHorizontalRatio: { } gx, GazeVerticalRatio: { } gy }
                ? Math.Min(5.0, Math.Sqrt(
                    Math.Pow(gx + ((obs.SignedHeadYawRatio ?? 0.0) / _activeThresholds.GazeHorizontalWeight) - _activeThresholds.GazeCalibrationOffsetX, 2) +
                    Math.Pow(gy + ((obs.SignedHeadPitchRatio ?? 0.0) / _activeThresholds.GazeVerticalWeight) - _activeThresholds.GazeCalibrationOffsetY, 2)))
                : null;

            var attentionEvent = AttentionEvent.Open(
                sessionId,
                state,
                sampledAt.UtcDateTime,
                state == AttentionState.CameraUnavailable ? null : classification.Confidence,
                note: classification.Reason,
                reasonCode: classification.Reason,
                meanEar: obs?.EyeAspectRatio is { } ear and >= 0 and <= 2 ? ear : null,
                peakMar: obs?.MouthAspectRatio is { } mar and >= 0 and <= 5 ? mar : null,
                gazeOffsetRatio: gazeOffset);

            await _events.AddAsync(attentionEvent, CancellationToken.None).ConfigureAwait(false);
            _openEvent = attentionEvent;
            _persistedState = state;
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not open an attention event.", ex);
            _persistedState = null;
            return false;
        }
    }

    private async Task CloseOpenEventAsync(DateTimeOffset endedAt)
    {
        var open = _openEvent;
        if (open is null)
            return;

        try
        {
            if (open.IsOpen)
            {
                var closeAt = endedAt.UtcDateTime < open.StartedAtUtc
                    ? open.StartedAtUtc
                    : endedAt.UtcDateTime;

                open.Close(closeAt);
            }

            await _events.UpdateAsync(open, CancellationToken.None).ConfigureAwait(false);
            _openEvent = null;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not close the open attention event.", ex);
        }
    }

    private async Task HandleSessionEndedAsync(DateTimeOffset sampledAt)
    {
        await CloseOpenEventAsync(sampledAt).ConfigureAwait(false);
        await NotifyObserversAsync(null, sampledAt).ConfigureAwait(false);

        _running = false;
        Interlocked.Exchange(ref _sessionEnded, 1);
        _pipeline.SampleProduced -= OnSampleProduced;
        _queue?.Writer.TryComplete();

        _logger.Warning(LogCategories.Attention, SessionEndedMessage);
    }

    public void SetOnlineClassState(bool isOnlineClass)
    {
        var previous = _isOnlineClass;
        _isOnlineClass = isOnlineClass;

        if (!_running || previous == isOnlineClass || !_monitorOnlyDuringClasses)
            return;

        var eligible = MonitoringEligibility.IsEligible(_monitoringEnabled, _monitorOnlyDuringClasses, isOnlineClass);
        _ = SyncPipelineForEligibilityAsync(eligible);
    }

    private async Task SyncPipelineForEligibilityAsync(bool eligible)
    {
        try
        {
            await _pipelineSyncGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var shouldRun = _running
                    && MonitoringEligibility.IsEligible(_monitoringEnabled, _monitorOnlyDuringClasses, _isOnlineClass);

                if (shouldRun)
                {
                    if (!_pipeline.IsRunning)
                        await _pipeline.StartAsync(CancellationToken.None).ConfigureAwait(false);
                }
                else if (_pipeline.IsRunning)
                {
                    await _pipeline.StopAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                _pipelineSyncGate.Release();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Could not synchronize attention pipeline with online-class eligibility ({ex.GetType().Name}).");
        }
    }

    private async Task<(AttentionThresholds Thresholds, bool MonitoringEnabled, bool MonitorOnlyDuringClasses)> LoadPolicyAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _settings.GetAsync(cancellationToken).ConfigureAwait(false);
            if (settings is null)
                return (_baseThresholds, true, false);

            return (
                _baseThresholds with
                {
                    DistractedAfterSeconds = settings.DistractionThresholdSeconds,
                    AbsentAfterSeconds = settings.AbsenceThresholdSeconds,
                    EnableEyeGazeTracking = settings.EnableEyeGazeTracking,
                    EnableYawnDetection = settings.EnableYawnDetection,
                    AllowNoteTakingDownGaze = settings.AllowNoteTakingDownGaze,
                    GazeCalibrationOffsetX = settings.GazeCalibrationOffsetX,
                    GazeCalibrationOffsetY = settings.GazeCalibrationOffsetY,
                },
                settings.MonitoringEnabled,
                settings.MonitorOnlyDuringClasses);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Could not read attention thresholds; using defaults ({ex.GetType().Name}).");
            return (_baseThresholds, true, false);
        }
    }

    private async Task<AttentionThresholds> LoadThresholdsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _settings.GetAsync(cancellationToken).ConfigureAwait(false);
            if (settings is null)
                return _baseThresholds;

            return _baseThresholds with
            {
                DistractedAfterSeconds = settings.DistractionThresholdSeconds,
                AbsentAfterSeconds = settings.AbsenceThresholdSeconds,
                EnableEyeGazeTracking = settings.EnableEyeGazeTracking,
                EnableYawnDetection = settings.EnableYawnDetection,
                AllowNoteTakingDownGaze = settings.AllowNoteTakingDownGaze,
                GazeCalibrationOffsetX = settings.GazeCalibrationOffsetX,
                GazeCalibrationOffsetY = settings.GazeCalibrationOffsetY,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Could not read attention thresholds; using defaults ({ex.GetType().Name}).");
            return _baseThresholds;
        }
    }

    private int TakeElapsedSeconds(DateTimeOffset sampledAt)
    {
        if (_lastSampleAt is { } last)
        {
            var elapsed = sampledAt - last;

            if (elapsed > TimeSpan.Zero && elapsed <= _options.MaxSampleGap)
                _pendingSeconds += elapsed.TotalSeconds;
            else if (elapsed > _options.MaxSampleGap)
                _pendingSeconds = 0;
        }

        _lastSampleAt = sampledAt;

        var seconds = (int)Math.Floor(_pendingSeconds);
        if (seconds > 0)
            _pendingSeconds -= seconds;

        return seconds;
    }

    private static double? ConfidenceFor(AttentionState state, AttentionClassification classification) =>
        state == AttentionState.CameraUnavailable ? null : classification.Confidence;

    private async ValueTask NotifyObserversAsync(
        AttentionState? state,
        DateTimeOffset observedAtUtc,
        string? reason = null)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await observer
                    .OnStateObservedAsync(state, observedAtUtc, reason, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Attention,
                    $"An attention state observer failed ({ex.GetType().Name}).");
            }
        }
    }

    private void OnSampleProduced(object? sender, AttentionSample sample)
    {
        var queue = _queue;
        if (queue is null || !_running || Volatile.Read(ref _sessionEnded) == 1)
            return;

        queue.Writer.TryWrite(new WorkItem(sample, Completion: null));
    }

    private sealed record WorkItem(AttentionSample Sample, TaskCompletionSource<bool>? Completion);
}
