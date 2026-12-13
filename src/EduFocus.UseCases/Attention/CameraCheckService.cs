using EduFocus.Domain.Attention;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Attention;

/// <summary>
/// Short camera check/calibration (UC08, issue #34). Runs only while the
/// attention pipeline is stopped so it never competes with the session for the
/// device. It opens the camera, analyzes a few frames in memory, always releases
/// the camera afterwards and never stores frames or landmarks.
/// </summary>
public sealed class CameraCheckService : ICameraCheckUseCase
{
    private readonly ICameraSessionUseCase _camera;
    private readonly IAttentionFrameAnalyzer _analyzer;
    private readonly IAttentionPipelineUseCase _pipeline;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly CameraCheckOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CameraCheckService(
        ICameraSessionUseCase camera,
        IAttentionFrameAnalyzer analyzer,
        IAttentionPipelineUseCase pipeline,
        IAppLogger logger,
        TimeProvider timeProvider,
        CameraCheckOptions options)
    {
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        _analyzer = analyzer ?? throw new ArgumentNullException(nameof(analyzer));
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.SampleCount is < CameraCheckOptions.MinSampleCount or > CameraCheckOptions.MaxSampleCount)
            throw new ArgumentOutOfRangeException(nameof(options), "The sample count is outside the supported range.");
        if (options.SampleInterval < CameraCheckOptions.MinSampleInterval
            || options.SampleInterval > CameraCheckOptions.MaxSampleInterval)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The sample interval is outside the supported range.");
        }
        if (options.Thresholds is null)
            throw new ArgumentNullException(nameof(options), "Check thresholds are required.");
        if (options.WarmUpDelay < TimeSpan.Zero || options.WarmUpDelay > CameraCheckOptions.MaxWarmUpDelay)
            throw new ArgumentOutOfRangeException(nameof(options), "The warm-up delay is outside the supported range.");

        _options = options;
    }

    public async Task<CameraHealthResult> RunAsync(
        CancellationToken cancellationToken = default,
        IProgress<CameraPreviewFrame>? preview = null)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var pipelineLock = (_pipeline as AttentionPipelineService)?.LifecycleGate;
            var lockedPipeline = false;
            if (pipelineLock is not null)
            {
                try
                {
                    await pipelineLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                    lockedPipeline = true;
                }
                catch (ObjectDisposedException)
                {
                    pipelineLock = null;
                }
            }

            try
            {
                if (_pipeline.IsRunning)
                    return Unavailable(CameraHealthProblem.MonitoringActive);

                var readings = new List<CameraCheckReading>(_options.SampleCount);
                var attemptedFrames = 0;
                var problem = CameraHealthProblem.None;
                var cameraStartAttempted = false;

                try
                {
                    cameraStartAttempted = true;
                    var open = await _camera.StartAsync(cancellationToken).ConfigureAwait(false);

                    if (!open.Success)
                    {
                        problem = CameraProblemMapper.FromFailure(open.Failure);
                    }
                    else
                    {
                        // Give auto-exposure time to settle so the first frames
                        // are not judged while the image is still ramping up.
                        if (_options.WarmUpDelay > TimeSpan.Zero)
                        {
                            await Task.Delay(_options.WarmUpDelay, _timeProvider, cancellationToken)
                                .ConfigureAwait(false);
                        }

                        for (var sample = 0; sample < _options.SampleCount; sample++)
                        {
                            if (_pipeline.IsRunning)
                                return Unavailable(CameraHealthProblem.MonitoringActive);

                            if (sample > 0)
                            {
                                await Task.Delay(_options.SampleInterval, _timeProvider, cancellationToken)
                                    .ConfigureAwait(false);
                            }

                            if (_pipeline.IsRunning)
                                return Unavailable(CameraHealthProblem.MonitoringActive);

                            attemptedFrames++;
                            var capture = await _camera.CaptureAsync(cancellationToken).ConfigureAwait(false);
                            var frame = capture.Frame;

                            if (!capture.Captured || frame is null)
                            {
                                if (readings.Count == 0)
                                    problem = CameraProblemMapper.FromFailure(capture.Failure);
                                break;
                            }

                            using (frame)
                            {
                                ReportPreview(frame, preview);

                                var analysis = Analyze(frame);

                                if (analysis is { Succeeded: true })
                                    readings.Add(new CameraCheckReading(
                                        analysis.Luminance,
                                        analysis.Face.FacePresent,
                                        analysis.FaceLuminance));
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error(LogCategories.Attention, "The camera check failed unexpectedly.", ex);
                    problem = CameraHealthProblem.Unknown;
                }
                finally
                {
                    if (cameraStartAttempted)
                        await StopCameraCoreAsync().ConfigureAwait(false);
                }

                return CameraHealthEvaluator.Evaluate(problem, readings, attemptedFrames, _options.Thresholds);
            }
            finally
            {
                if (lockedPipeline)
                    pipelineLock?.Release();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<GazeCalibrationCheckResult> CalibrateGazeCenterAsync(
        IProgress<CameraPreviewFrame>? preview = null,
        IProgress<int>? countdownSeconds = null,
        CancellationToken cancellationToken = default)
    {
        const int calibrationSteps = 6;
        var stepInterval = TimeSpan.FromMilliseconds(500);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var pipelineLock = (_pipeline as AttentionPipelineService)?.LifecycleGate;
            var lockedPipeline = false;
            if (pipelineLock is not null)
            {
                try
                {
                    await pipelineLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                    lockedPipeline = true;
                }
                catch (ObjectDisposedException)
                {
                    pipelineLock = null;
                }
            }

            try
            {
                if (_pipeline.IsRunning)
                {
                    return new GazeCalibrationCheckResult(
                        Succeeded: false,
                        OffsetX: 0,
                        OffsetY: 0,
                        ValidSampleCount: 0,
                        Message: "Không thể hiệu chuẩn khi phiên giám sát đang chạy. Hãy tạm tắt bảo vệ hoặc thử trước phiên học.");
                }

                var samples = new List<(double GazeX, double GazeY, bool Reliable)>(calibrationSteps);
                var cameraStartAttempted = false;

                try
                {
                    cameraStartAttempted = true;
                    var open = await _camera.StartAsync(cancellationToken).ConfigureAwait(false);
                    if (!open.Success)
                    {
                        return new GazeCalibrationCheckResult(
                            Succeeded: false,
                            OffsetX: 0,
                            OffsetY: 0,
                            ValidSampleCount: 0,
                            Message: "Không thể mở camera để hiệu chuẩn hướng nhìn.");
                    }

                    if (_options.WarmUpDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(_options.WarmUpDelay, _timeProvider, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    for (var step = 0; step < calibrationSteps; step++)
                    {
                        var remainingSec = Math.Max(1, 3 - (step / 2));
                        countdownSeconds?.Report(remainingSec);

                        if (step > 0)
                        {
                            await Task.Delay(stepInterval, _timeProvider, cancellationToken)
                                .ConfigureAwait(false);
                        }

                        var capture = await _camera.CaptureAsync(cancellationToken).ConfigureAwait(false);
                        if (!capture.Captured || capture.Frame is null)
                            continue;

                        using (var frame = capture.Frame)
                        {
                            ReportPreview(frame, preview);
                            var analysis = Analyze(frame);
                            if (analysis is not { Succeeded: true } || !analysis.Face.FacePresent)
                                continue;

                            if (analysis.Face.GazeReliable
                                && analysis.Face.GazeHorizontalRatio.HasValue
                                && analysis.Face.GazeVerticalRatio.HasValue)
                            {
                                // Combine iris ratio with head-pose ratio in gaze-equivalent units so
                                // signedYaw + 1.35 * (gazeX - offsetX) == 0 and
                                // signedPitch + 1.25 * (gazeY - offsetY) == 0 at calibrated screen center (#231).
                                var combinedCenterX = analysis.Face.GazeHorizontalRatio.Value
                                    + ((analysis.Face.SignedHeadYawRatio ?? 0.0) / 1.35);
                                var combinedCenterY = analysis.Face.GazeVerticalRatio.Value
                                    + ((analysis.Face.SignedHeadPitchRatio ?? 0.0) / 1.25);
                                samples.Add((combinedCenterX, combinedCenterY, true));
                            }
                            else if (analysis.Face.LandmarksAvailable)
                            {
                                // Stage-1 head-pose fallback centering when 478-point iris model is absent:
                                // positive SignedHeadYawRatio requires a positive GazeCalibrationOffsetX so
                                // signedYaw + weight * (0 - offsetX) == 0 instead of doubling the off-center angle.
                                var approxX = Math.Clamp((analysis.Face.SignedHeadYawRatio ?? 0.0) / 1.35, -0.35, 0.35);
                                var approxY = Math.Clamp((analysis.Face.SignedHeadPitchRatio ?? 0.0) / 1.25, -0.35, 0.35);
                                samples.Add((approxX, approxY, true));
                            }
                        }
                    }
                }
                finally
                {
                    if (cameraStartAttempted)
                        await StopCameraCoreAsync().ConfigureAwait(false);
                }

                var computed = GazeAndFatigueMetrics.ComputeCalibrationOffset(samples);
                if (!computed.Succeeded)
                {
                    return new GazeCalibrationCheckResult(
                        Succeeded: false,
                        OffsetX: 0,
                        OffsetY: 0,
                        ValidSampleCount: computed.ValidSampleCount,
                        Message: computed.FailureReason ?? "Không thu đủ mẫu ánh mắt hợp lệ để hiệu chuẩn.");
                }

                return new GazeCalibrationCheckResult(
                    Succeeded: true,
                    OffsetX: computed.OffsetX,
                    OffsetY: computed.OffsetY,
                    ValidSampleCount: computed.ValidSampleCount,
                    Message: $"Đã hiệu chuẩn hướng nhìn thành công ({computed.ValidSampleCount} mẫu hợp lệ).");
            }
            finally
            {
                if (lockedPipeline)
                    pipelineLock?.Release();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ReportPreview(CameraFrame frame, IProgress<CameraPreviewFrame>? preview)
    {
        if (preview is null)
            return;

        try
        {
            preview.Report(new CameraPreviewFrame(frame.Width, frame.Height, frame.Pixels.ToArray()));
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Camera check could not report a preview frame: {ex.GetType().Name}.");
        }
    }

    private AttentionFrameResult? Analyze(CameraFrame frame)
    {
        try
        {
            var result = _analyzer.Analyze(frame);

            if (!result.Succeeded)
                _logger.Warning(LogCategories.Attention, $"Camera check skipped a frame: {result.Error}");

            return result;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Camera check could not analyze a frame: {ex.GetType().Name}.");
            return null;
        }
    }

    private async Task StopCameraCoreAsync()
    {
        try
        {
            await _camera.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not close the camera after the check.", ex);
        }
    }

    private static CameraHealthResult Unavailable(CameraHealthProblem problem) =>
        new(CameraHealth.Unavailable, problem, AttemptedFrames: 0, AnalyzedFrames: 0, FaceFrames: 0, MeanLuminance: null);
}
