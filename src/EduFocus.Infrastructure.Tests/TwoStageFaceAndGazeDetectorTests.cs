using System.Security.Cryptography;
using EduFocus.Domain.Attention;
using EduFocus.Infrastructure.Attention;
using EduFocus.Infrastructure.Attention.Detection;
using FluentAssertions;
using OpenCvSharp;
using Xunit;

namespace EduFocus.Infrastructure.Tests;

public sealed class TwoStageFaceAndGazeDetectorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        "edufocus-twostage-tests",
        Guid.NewGuid().ToString("N"));

    public TwoStageFaceAndGazeDetectorTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Enriches_stage1_face_with_stage2_ear_mar_and_iris_gaze_and_pads_roi_by_twenty_percent()
    {
        var stage1 = new StubStage1Detector
        {
            Result = CreateStage1Face(x: 100, y: 80, width: 200, height: 200),
        };
        var stage2 = new StubStage2Extractor
        {
            Result = new FaceMeshIrisExtractionResult(
                FacePresent: true,
                MeshConfidence: 0.93f,
                EyeAspectRatio: 0.29,
                MouthAspectRatio: 0.66,
                GazeHorizontalRatio: 0.24,
                GazeVerticalRatio: -0.05,
                GazeReliable: true,
                SignedHeadYawRatio: 0.06,
                SignedHeadPitchRatio: 0.03),
        };

        using var detector = new TwoStageFaceAndGazeDetector(stage1, stage2, new TestLogger());
        using var frame = new Mat(480, 640, MatType.CV_8UC3, Scalar.All(120));

        detector.Capabilities.Should().Be(AttentionCapabilities.EyeGazeAndYawn);
        var observation = detector.Detect(frame);

        observation.FacePresent.Should().BeTrue();
        observation.EyeAspectRatio.Should().BeApproximately(0.29, 1e-4);
        observation.MouthAspectRatio.Should().BeApproximately(0.66, 1e-4);
        observation.GazeHorizontalRatio.Should().BeApproximately(0.24, 1e-4);
        observation.GazeVerticalRatio.Should().BeApproximately(-0.05, 1e-4);
        observation.GazeReliable.Should().BeTrue();
        observation.SignedHeadYawRatio.Should().BeApproximately(0.06, 1e-4);

        // 20% padded ROI around (100, 80, 200, 200) -> (60, 40, 280, 280)
        stage2.LastRoi.Should().Be(new Rect(60, 40, 280, 280));
    }

    [Fact]
    public void Falls_back_gracefully_to_stage1_and_logs_warning_once_when_stage2_throws_or_is_unentitled()
    {
        var logger = new TestLogger();
        var stage1 = new StubStage1Detector
        {
            Result = CreateStage1Face(120, 100, 180, 180),
        };
        var stage2 = new StubStage2Extractor
        {
            ThrowOnExtract = new InvalidOperationException("corrupted mesh output"),
        };

        using var detector = new TwoStageFaceAndGazeDetector(stage1, stage2, logger);
        using var frame = new Mat(480, 640, MatType.CV_8UC3, Scalar.All(110));

        var first = detector.Detect(frame);
        var second = detector.Detect(frame);

        first.FacePresent.Should().BeTrue();
        first.EyeAspectRatio.Should().BeNull();
        second.FacePresent.Should().BeTrue();
        detector.Capabilities.Should().Be(AttentionCapabilities.BasicHeadPoseOnly);
        logger.Warnings.Should().ContainSingle(w => w.Contains("InvalidOperationException"));
    }

    [Fact]
    public void VerifyModelFileIntegrity_enforces_sha256_hash_and_factory_falls_back_when_stage2_model_missing_or_tampered()
    {
        var fakeStage2Model = Path.Combine(_tempDir, "face_landmark_with_iris_int8.onnx");
        var modelBytes = "synthetic-model-bytes-for-hash-verification"u8.ToArray();
        File.WriteAllBytes(fakeStage2Model, modelBytes);
        var validSha256 = Convert.ToHexString(SHA256.HashData(modelBytes));
        var wrongSha256 = new string('F', 64);

        // Valid SHA-256 passes integrity check
        var validCheck = () => OnnxFaceMeshIrisExtractor.VerifyModelFileIntegrity(fakeStage2Model, validSha256);
        validCheck.Should().NotThrow();

        // Tampered SHA-256 throws CryptographicException
        var tamperedCheck = () => OnnxFaceMeshIrisExtractor.VerifyModelFileIntegrity(fakeStage2Model, wrongSha256);
        tamperedCheck.Should().Throw<CryptographicException>();

        // Missing or tampered Stage-2 model degrades cleanly to Stage-1 detector with single warning log
        var logger = new TestLogger();
        var stage1 = new StubStage1Detector { Result = CreateStage1Face(100, 100, 160, 160) };
        var options = new AttentionAnalyzerOptions(
            EnableSecondStageGazeAndYawn: true,
            FaceMeshIrisModelPath: fakeStage2Model,
            ExpectedFaceMeshModelSha256: wrongSha256);

        using var fallbackDetector = AttentionAnalyzerFactory.WrapWithOptionalSecondStage(
            stage1,
            options,
            _tempDir,
            logger);

        fallbackDetector.Capabilities.Should().Be(AttentionCapabilities.BasicHeadPoseOnly);
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public void FetchModels_script_installer_and_CreateLazy_pin_Stage2_FaceMesh_ONNX_hash_and_pre_load_capabilities()
    {
        var repoRoot = FindRepositoryRoot();
        var fetchScript = File.ReadAllText(Path.Combine(repoRoot, "tools", "AttentionPipelineSpike", "fetch-models.ps1"));
        fetchScript.Should().Contain(AttentionAnalyzerFactory.DefaultFaceMeshInt8ModelFileName);
        fetchScript.Should().Contain(OnnxFaceMeshIrisExtractor.DefaultExpectedModelSha256);

        var buildInstaller = File.ReadAllText(Path.Combine(repoRoot, "installer", "Build-Installer.ps1"));
        buildInstaller.Should().Contain(AttentionAnalyzerFactory.DefaultFaceMeshInt8ModelFileName);

        var releaseYml = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "release.yml"));
        releaseYml.Should().Contain(AttentionAnalyzerFactory.DefaultFaceMeshInt8ModelFileName);

        // Lazy analyzer reports EyeGazeAndYawn before first frame when Stage-2 file exists and license is entitled
        var modelPath = Path.Combine(_tempDir, AttentionAnalyzerFactory.DefaultFaceMeshInt8ModelFileName);
        File.WriteAllBytes(modelPath, [1, 2, 3, 4]);

        var entitled = true;
        using var lazy = AttentionAnalyzerFactory.CreateLazy(
            "yunet",
            new AttentionAnalyzerOptions(IsAdvancedAttentionEntitled: () => entitled),
            _tempDir);
        lazy.Capabilities.Should().Be(AttentionCapabilities.EyeGazeAndYawn);

        entitled = false;
        lazy.Capabilities.Should().Be(AttentionCapabilities.BasicHeadPoseOnly);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "EduFocus.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate EduFocus.slnx repository root.");
    }

    private static FaceObservation CreateStage1Face(float x, float y, float width, float height) => new(
        CameraAvailable: true,
        FacePresent: true,
        FaceCount: 1,
        Confidence: 0.91f,
        X: x,
        Y: y,
        Width: width,
        Height: height,
        RightEye: new Landmark(x + width * 0.3f, y + height * 0.35f),
        LeftEye: new Landmark(x + width * 0.7f, y + height * 0.35f),
        Nose: new Landmark(x + width * 0.5f, y + height * 0.55f),
        RightMouth: new Landmark(x + width * 0.35f, y + height * 0.75f),
        LeftMouth: new Landmark(x + width * 0.65f, y + height * 0.75f),
        EyeCount: 2,
        HeadYawRatio: 0.04,
        HeadPitchRatio: 0.03,
        LandmarksAvailable: true,
        SignedHeadYawRatio: 0.04,
        SignedHeadPitchRatio: 0.03);

    private sealed class StubStage1Detector : IFaceDetector
    {
        public FaceObservation Result { get; set; } = FaceObservation.NoFace;
        public string Name => "stub-stage1";
        public string Model => "Stub YuNet";
        public long LoadMs => 2;
        public FaceObservation Detect(Mat bgrFrame) => Result;
        public void Dispose() { }
    }

    private sealed class StubStage2Extractor : IFaceLandmarkIrisExtractor
    {
        public FaceMeshIrisExtractionResult? Result { get; set; }
        public Exception? ThrowOnExtract { get; set; }
        public Rect LastRoi { get; private set; }
        public string ModelInfo => "Stub FaceMeshIris 478";
        public long LoadMs => 4;

        public FaceMeshIrisExtractionResult? Extract(Mat bgrFrame, Rect faceRoi)
        {
            LastRoi = faceRoi;
            if (ThrowOnExtract is not null)
                throw ThrowOnExtract;

            return Result;
        }

        public void Dispose() { }
    }
}
