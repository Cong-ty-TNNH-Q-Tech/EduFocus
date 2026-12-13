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

    [Fact]
    public void ComputePaddedFaceRoi_uses_square_crop_and_RescaleLandmarksToRoiPixels_preserves_exact_EAR_and_MAR_on_rectangular_ROIs()
    {
        // 1. Portrait rectangular Stage-1 face (180x250) inside 640x480 frame -> square 350x350 ROI
        var portraitFace = CreateStage1Face(x: 200, y: 100, width: 180, height: 250);
        var portraitRoi = TwoStageFaceAndGazeDetector.ComputePaddedFaceRoi(portraitFace, 640, 480);
        portraitRoi.Width.Should().Be(350);
        portraitRoi.Height.Should().Be(350);

        // 2. Build physical ground-truth 478 landmarks (EAR = 0.25, MAR = 0.68)
        var physical = CreatePhysicalFaceLandmarks();
        var groundTruth = LandmarkGeometryCalculator.Compute(physical, meshConfidence: 0.95f);
        groundTruth.EyeAspectRatio.Should().BeApproximately(0.25, 1e-4);
        groundTruth.MouthAspectRatio.Should().BeApproximately(0.68, 1e-4);

        // 3. Simulate anisotropic squash into 192x192 tensor from BOTH a tall 180x250 ROI
        //    and an edge-clipped wide 220x140 ROI, then rescale back via RescaleLandmarksToRoiPixels!
        foreach (var (roiW, roiH, normalized01) in new[] { (180, 250, false), (220, 140, false), (180, 250, true), (220, 140, true) })
        {
            var tensorCoords = new Point3f[LandmarkGeometryCalculator.RequiredLandmarkCount];
            var maxCoord = 0f;
            for (var i = 0; i < tensorCoords.Length; i++)
            {
                var xNorm = physical[i].X / roiW;
                var yNorm = physical[i].Y / roiH;
                var zNorm = physical[i].Z / roiW;
                var tx = normalized01 ? xNorm : xNorm * 192f;
                var ty = normalized01 ? yNorm : yNorm * 192f;
                var tz = normalized01 ? zNorm : zNorm * 192f;
                maxCoord = MathF.Max(maxCoord, MathF.Max(MathF.Abs(tx), MathF.Abs(ty)));
                tensorCoords[i] = new Point3f(tx, ty, tz);
            }

            OnnxFaceMeshIrisExtractor.RescaleLandmarksToRoiPixels(
                tensorCoords,
                maxCoord,
                inputWidth: 192,
                inputHeight: 192,
                roiWidth: roiW,
                roiHeight: roiH);

            var recovered = LandmarkGeometryCalculator.Compute(tensorCoords, meshConfidence: 0.95f);
            recovered.EyeAspectRatio.Should().BeApproximately(groundTruth.EyeAspectRatio, 1e-4);
            recovered.MouthAspectRatio.Should().BeApproximately(groundTruth.MouthAspectRatio, 1e-4);
        }
    }

    private static Point3f[] CreatePhysicalFaceLandmarks()
    {
        var pts = new Point3f[LandmarkGeometryCalculator.RequiredLandmarkCount];

        // Left eye: width 40 (x=40..80, y=60), vertical height 10 -> EAR = 10 / 40 = 0.25
        pts[33] = new Point3f(40, 60, 0);
        pts[160] = new Point3f(52, 55, 0);
        pts[158] = new Point3f(68, 55, 0);
        pts[133] = new Point3f(80, 60, 0);
        pts[153] = new Point3f(68, 65, 0);
        pts[144] = new Point3f(52, 65, 0);
        pts[468] = new Point3f(60, 60, 0);

        // Right eye: width 40 (x=120..160, y=60), vertical height 10 -> EAR = 0.25
        pts[362] = new Point3f(120, 60, 0);
        pts[385] = new Point3f(132, 55, 0);
        pts[387] = new Point3f(148, 55, 0);
        pts[263] = new Point3f(160, 60, 0);
        pts[373] = new Point3f(148, 65, 0);
        pts[380] = new Point3f(132, 65, 0);
        pts[473] = new Point3f(140, 60, 0);

        // Nose & outer mouth corners for head pose
        pts[1] = new Point3f(100, 95, 0);
        pts[61] = new Point3f(75, 130, 0);
        pts[291] = new Point3f(125, 130, 0);

        // Inner mouth: width 50 (x=75..125, y=130), vertical opening 34 (y=113..147) -> MAR = 34 / 50 = 0.68
        pts[78] = new Point3f(75, 130, 0);
        pts[81] = new Point3f(90, 113, 0);
        pts[13] = new Point3f(100, 113, 0);
        pts[311] = new Point3f(110, 113, 0);
        pts[308] = new Point3f(125, 130, 0);
        pts[402] = new Point3f(110, 147, 0);
        pts[14] = new Point3f(100, 147, 0);
        pts[178] = new Point3f(90, 147, 0);

        return pts;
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
