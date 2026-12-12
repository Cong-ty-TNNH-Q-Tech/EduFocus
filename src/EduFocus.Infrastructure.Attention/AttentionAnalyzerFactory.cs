using EduFocus.Domain.Attention;
using EduFocus.Infrastructure.Attention.Detection;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.Infrastructure.Attention;

public static class AttentionAnalyzerFactory
{
    public const string DefaultFaceMeshInt8ModelFileName = "face_landmark_with_iris_int8.onnx";
    public const string AlternateFaceMeshModelFileName = "face_landmark_with_iris.onnx";

    public static IAttentionFrameAnalyzer Create(
        string backend,
        AttentionAnalyzerOptions options,
        string modelDirectory,
        IAppLogger? logger = null)
    {
        var detector = CreateDetector(backend, options, modelDirectory, logger);
        return new OpenCvAttentionFrameAnalyzer(detector);
    }

    public static IAttentionFrameAnalyzer CreateLazy(
        string backend,
        AttentionAnalyzerOptions options,
        string modelDirectory,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backend);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelDirectory);

        return new LazyAttentionFrameAnalyzer(backend, options, modelDirectory, logger);
    }

    public static IFaceDetector CreateDetector(
        string backend,
        AttentionAnalyzerOptions options,
        string modelDirectory,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backend);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelDirectory);

        return backend.Trim().ToLowerInvariant() switch
        {
            "yunet" => WrapWithOptionalSecondStage(CreateYuNet(options, modelDirectory), options, modelDirectory, logger),
            "haar" => CreateHaar(modelDirectory),
            _ => throw new ArgumentException($"Unknown backend: {backend}. Supported: yunet, haar.", nameof(backend)),
        };
    }

    public static IFaceDetector WrapWithOptionalSecondStage(
        IFaceDetector stage1,
        AttentionAnalyzerOptions options,
        string modelDirectory,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(stage1);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelDirectory);

        if (!options.EnableSecondStageGazeAndYawn)
            return new TwoStageFaceAndGazeDetector(stage1, stage2: null, logger, options.IsAdvancedAttentionEntitled);

        var candidatePath = ResolveSecondStageModelPath(options, modelDirectory);
        if (candidatePath is null || !File.Exists(candidatePath))
        {
            logger?.Warning(
                LogCategories.Attention,
                "Stage-2 FaceMeshIris ONNX model is not present; degrading gracefully to Stage-1 basic head-pose attention.");
            return new TwoStageFaceAndGazeDetector(stage1, stage2: null, logger, options.IsAdvancedAttentionEntitled);
        }

        try
        {
            var stage2 = new OnnxFaceMeshIrisExtractor(candidatePath, options.ExpectedFaceMeshModelSha256);
            return new TwoStageFaceAndGazeDetector(stage1, stage2, logger, options.IsAdvancedAttentionEntitled);
        }
        catch (Exception ex)
        {
            logger?.Warning(
                LogCategories.Attention,
                $"Stage-2 FaceMeshIris initialization skipped ({ex.GetType().Name}); degrading gracefully to Stage-1 basic head-pose attention.");
            return new TwoStageFaceAndGazeDetector(stage1, stage2: null, logger, options.IsAdvancedAttentionEntitled);
        }
    }

    private static string? ResolveSecondStageModelPath(AttentionAnalyzerOptions options, string modelDirectory)
    {
        if (!string.IsNullOrWhiteSpace(options.FaceMeshIrisModelPath))
        {
            return Path.IsPathRooted(options.FaceMeshIrisModelPath)
                ? options.FaceMeshIrisModelPath
                : Path.Combine(modelDirectory, options.FaceMeshIrisModelPath);
        }

        var int8Candidate = Path.Combine(modelDirectory, DefaultFaceMeshInt8ModelFileName);
        if (File.Exists(int8Candidate))
            return int8Candidate;

        var floatCandidate = Path.Combine(modelDirectory, AlternateFaceMeshModelFileName);
        return File.Exists(floatCandidate) ? floatCandidate : null;
    }

    private static YuNetOnnxDetector CreateYuNet(AttentionAnalyzerOptions options, string modelDirectory)
    {
        var modelPath = Path.Combine(modelDirectory, "face_detection_yunet_2023mar.onnx");
        if (!File.Exists(modelPath))
            throw new FileNotFoundException("YuNet model not found.", modelPath);

        return new YuNetOnnxDetector(
            modelPath,
            options.OnnxThreads,
            options.ScoreThreshold,
            options.NmsThreshold);
    }

    private static HaarCascadeDetector CreateHaar(string modelDirectory)
    {
        var facePath = Path.Combine(modelDirectory, "haarcascade_frontalface_default.xml");
        var eyePath = Path.Combine(modelDirectory, "haarcascade_eye.xml");

        if (!File.Exists(facePath))
            throw new FileNotFoundException("Haar face cascade not found.", facePath);
        if (!File.Exists(eyePath))
            throw new FileNotFoundException("Haar eye cascade not found.", eyePath);

        return new HaarCascadeDetector(facePath, eyePath);
    }

    private sealed class LazyAttentionFrameAnalyzer : IAttentionFrameAnalyzer
    {
        private readonly string _backend;
        private readonly AttentionAnalyzerOptions _options;
        private readonly string _modelDirectory;
        private readonly IAppLogger? _logger;
        private readonly object _gate = new();
        private IAttentionFrameAnalyzer? _inner;
        private bool _disposed;

        public LazyAttentionFrameAnalyzer(
            string backend,
            AttentionAnalyzerOptions options,
            string modelDirectory,
            IAppLogger? logger)
        {
            _backend = backend;
            _options = options;
            _modelDirectory = modelDirectory;
            _logger = logger;
        }

        public string BackendName
        {
            get
            {
                lock (_gate)
                {
                    return _inner?.BackendName ?? _backend;
                }
            }
        }

        public string ModelInfo
        {
            get
            {
                lock (_gate)
                {
                    return _inner?.ModelInfo ?? "deferred";
                }
            }
        }

        public long ModelLoadMs
        {
            get
            {
                lock (_gate)
                {
                    return _inner?.ModelLoadMs ?? 0;
                }
            }
        }

        public AttentionCapabilities Capabilities
        {
            get
            {
                lock (_gate)
                {
                    if (_inner is not null)
                        return _inner.Capabilities;

                    var stage2Entitled = _options.IsAdvancedAttentionEntitled?.Invoke() ?? true;
                    var stage2Present = _options.EnableSecondStageGazeAndYawn
                        && stage2Entitled
                        && ResolveSecondStageModelPath(_options, _modelDirectory) is { } modelPath
                        && File.Exists(modelPath);

                    return stage2Present
                        ? AttentionCapabilities.EyeGazeAndYawn
                        : AttentionCapabilities.BasicHeadPoseOnly;
                }
            }
        }

        public AttentionFrameResult Analyze(CameraFrame frame)
        {
            ArgumentNullException.ThrowIfNull(frame);

            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (_inner is null)
                {
                    try
                    {
                        _inner = Create(_backend, _options, _modelDirectory, _logger);
                    }
                    catch (FileNotFoundException) when (
                        !string.Equals(_backend.Trim(), "haar", StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(_modelDirectory, "haarcascade_frontalface_default.xml"))
                        && File.Exists(Path.Combine(_modelDirectory, "haarcascade_eye.xml")))
                    {
                        _inner = Create("haar", _options, _modelDirectory, _logger);
                    }
                    catch (Exception ex)
                    {
                        return new AttentionFrameResult(
                            FaceObservation.NoFace,
                            Luminance: 0,
                            DetectMs: 0,
                            Error: $"detector-error: {ex.GetType().Name}: {ex.Message}");
                    }
                }

                return _inner.Analyze(frame);
            }
        }

        public void Dispose()
        {
            IAttentionFrameAnalyzer? inner;
            lock (_gate)
            {
                if (_disposed)
                    return;

                _disposed = true;
                inner = _inner;
                _inner = null;
            }

            inner?.Dispose();
        }
    }
}
