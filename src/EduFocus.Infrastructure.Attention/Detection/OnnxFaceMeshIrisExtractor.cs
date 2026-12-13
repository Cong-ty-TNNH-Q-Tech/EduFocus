using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention.Detection;

/// <summary>
/// Stage-2 ONNX Face Mesh + Iris extractor (192x192 RGB float32 -> 478 landmarks -> scalar EAR/MAR/Gaze).
/// Verifies optional SHA-256 integrity before loading ONNX weights and zeroes all intermediate buffers in finally.
/// </summary>
public sealed class OnnxFaceMeshIrisExtractor : IFaceLandmarkIrisExtractor
{
    public const string DefaultExpectedModelSha256 =
        "D16E5A55E6A480284D468EE32469692464049518C311662AB3956681DE31E3E9";

    private const long MaxAllowedModelBytes = 64L * 1024 * 1024;
    private const int DefaultInputSize = 192;

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly int _inputWidth;
    private readonly int _inputHeight;
    private readonly bool _isNchw;
    private readonly object _gate = new();
    private bool _disposed;

    public OnnxFaceMeshIrisExtractor(string modelPath, string? expectedSha256Hex = null)
    {
        VerifyModelFileIntegrity(modelPath, expectedSha256Hex);

        var sw = Stopwatch.StartNew();
        using var sessionOptions = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            EnableCpuMemArena = true,
        };

        var session = new InferenceSession(modelPath, sessionOptions);
        try
        {
            if (session.InputMetadata.Count == 0)
                throw new InvalidOperationException("FaceMeshIris ONNX model defines no input tensor.");

            _inputName = session.InputMetadata.Keys.First();
            var dims = session.InputMetadata[_inputName].Dimensions;
            (_inputHeight, _inputWidth, _isNchw) = ResolveInputLayout(dims);

            sw.Stop();
            LoadMs = sw.ElapsedMilliseconds;
            ModelInfo = $"FaceMeshIris 478 ONNX ({new FileInfo(modelPath).Length / 1024.0:F1} KiB)";
            _session = session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public string ModelInfo { get; }

    public long LoadMs { get; }

    public static void VerifyModelFileIntegrity(string modelPath, string? expectedSha256Hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        var info = new FileInfo(modelPath);
        if (!info.Exists)
            throw new FileNotFoundException("FaceMeshIris ONNX model file not found.", modelPath);

        if (info.Length <= 0 || info.Length > MaxAllowedModelBytes)
            throw new InvalidDataException($"FaceMeshIris ONNX model size ({info.Length} bytes) is outside allowed bounds.");

        if (string.IsNullOrWhiteSpace(expectedSha256Hex))
            return;

        var normalizedHex = expectedSha256Hex
            .Replace(":", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (normalizedHex.Length != 64 || !normalizedHex.All(Uri.IsHexDigit))
            throw new CryptographicException("Configured ExpectedFaceMeshModelSha256 is not a valid 64-character SHA-256 hex digest.");

        var expectedBytes = Convert.FromHexString(normalizedHex);
        using var stream = File.OpenRead(modelPath);
        var actualBytes = SHA256.HashData(stream);

        if (!CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            throw new CryptographicException("FaceMeshIris ONNX model SHA-256 hash mismatch.");
    }

    public FaceMeshIrisExtractionResult? Extract(Mat bgrFrame, Rect faceRoi)
    {
        ArgumentNullException.ThrowIfNull(bgrFrame);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ExtractCore(bgrFrame, faceRoi);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _session.Dispose();
        }
    }

    private FaceMeshIrisExtractionResult? ExtractCore(Mat bgrFrame, Rect faceRoi)
    {
        var clamped = ClampRoi(faceRoi, bgrFrame.Width, bgrFrame.Height);
        if (clamped.Width < 16 || clamped.Height < 16)
            return null;

        float[]? inputBuffer = null;
        Point3f[]? points = null;
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue>? results = null;

        using var subMat = new Mat(bgrFrame, clamped);
        using var resized = new Mat();
        using var rgb = new Mat();

        try
        {
            Cv2.Resize(subMat, resized, new Size(_inputWidth, _inputHeight), 0, 0, InterpolationFlags.Linear);
            Cv2.CvtColor(resized, rgb, ColorConversionCodes.BGR2RGB);

            rgb.GetArray(out byte[] rawRgb);
            try
            {
                inputBuffer = new float[3 * _inputHeight * _inputWidth];
                FillNormalizedInputBuffer(rawRgb, inputBuffer, _inputHeight, _inputWidth, _isNchw);
            }
            finally
            {
                Array.Clear(rawRgb);
            }

            var shape = _isNchw
                ? new[] { 1, 3, _inputHeight, _inputWidth }
                : new[] { 1, _inputHeight, _inputWidth, 3 };
            var tensor = new DenseTensor<float>(inputBuffer, shape);

            results = _session.Run([NamedOnnxValue.CreateFromTensor(_inputName, tensor)]);
            Tensor<float>? landmarkTensor = null;
            var meshConfidence = 0.90f;
            var confidenceAssigned = false;

            foreach (var output in results)
            {
                var t = output.AsTensor<float>();
                if (t.Length >= LandmarkGeometryCalculator.RequiredLandmarkCount * 3
                    && (landmarkTensor is null || t.Length > landmarkTensor.Length))
                {
                    landmarkTensor = t;
                }
                else if (t.Length == 1 && !confidenceAssigned)
                {
                    confidenceAssigned = true;
                    var rawScore = t.GetValue(0);
                    var isLogitOutput = output.Name.StartsWith("Identity", StringComparison.OrdinalIgnoreCase);
                    meshConfidence = (!isLogitOutput && rawScore is >= 0f and <= 1f)
                        ? rawScore
                        : 1.0f / (1.0f + MathF.Exp(-Math.Clamp(rawScore, -20f, 20f)));
                }
            }

            if (landmarkTensor is null || meshConfidence < 0.35f)
                return null;

            points = new Point3f[LandmarkGeometryCalculator.RequiredLandmarkCount];
            var maxCoord = 0f;
            for (var i = 0; i < LandmarkGeometryCalculator.RequiredLandmarkCount; i++)
            {
                var x = landmarkTensor.GetValue(i * 3);
                var y = landmarkTensor.GetValue(i * 3 + 1);
                var z = landmarkTensor.GetValue(i * 3 + 2);
                maxCoord = MathF.Max(maxCoord, MathF.Max(MathF.Abs(x), MathF.Abs(y)));
                points[i] = new Point3f(x, y, z);
            }

            RescaleLandmarksToRoiPixels(
                points,
                maxCoord,
                _inputWidth,
                _inputHeight,
                clamped.Width,
                clamped.Height);

            return LandmarkGeometryCalculator.Compute(points, meshConfidence);
        }
        finally
        {
            results?.Dispose();
            if (inputBuffer is not null)
                Array.Clear(inputBuffer);
            if (points is not null)
                Array.Clear(points);
        }
    }

    /// <summary>
    /// Rescales 478 FaceMesh+Iris landmarks from the model's square tensor coordinates
    /// (<c>[0..1]</c> or <c>[0..inputWidth]×[0..inputHeight]</c>) back into the physical
    /// pixel coordinate space of <c>clamped</c> (<c>roiWidth × roiHeight</c>) so EAR, MAR,
    /// and Iris Gaze remain invariant even when the cropped ROI is rectangular or clipped at frame edges (#219).
    /// </summary>
    public static void RescaleLandmarksToRoiPixels(
        Span<Point3f> points,
        float maxCoord,
        int inputWidth,
        int inputHeight,
        int roiWidth,
        int roiHeight)
    {
        if (points.IsEmpty || roiWidth <= 0 || roiHeight <= 0)
            return;

        if (maxCoord <= 2.0f)
        {
            var scaleX = (float)roiWidth;
            var scaleY = (float)roiHeight;
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = new Point3f(
                    points[i].X * scaleX,
                    points[i].Y * scaleY,
                    points[i].Z * scaleX);
            }

            return;
        }

        var pixelScaleX = (float)roiWidth / Math.Max(1, inputWidth);
        var pixelScaleY = (float)roiHeight / Math.Max(1, inputHeight);
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new Point3f(
                points[i].X * pixelScaleX,
                points[i].Y * pixelScaleY,
                points[i].Z * pixelScaleX);
        }
    }

    private static void FillNormalizedInputBuffer(
        byte[] rawRgb,
        float[] destination,
        int height,
        int width,
        bool isNchw)
    {
        const float inv255 = 1.0f / 255.0f;
        var pixelCount = height * width;

        if (!isNchw)
        {
            for (var i = 0; i < rawRgb.Length && i < destination.Length; i++)
                destination[i] = rawRgb[i] * inv255;
            return;
        }

        for (var p = 0; p < pixelCount; p++)
        {
            var src = p * 3;
            destination[p] = rawRgb[src] * inv255;
            destination[pixelCount + p] = rawRgb[src + 1] * inv255;
            destination[2 * pixelCount + p] = rawRgb[src + 2] * inv255;
        }
    }

    private static (int Height, int Width, bool IsNchw) ResolveInputLayout(int[] dims)
    {
        if (dims.Length == 4)
        {
            if (dims[1] == 3)
            {
                var h = dims[2] > 0 ? dims[2] : DefaultInputSize;
                var w = dims[3] > 0 ? dims[3] : DefaultInputSize;
                return (h, w, true);
            }

            if (dims[3] == 3)
            {
                var h = dims[1] > 0 ? dims[1] : DefaultInputSize;
                var w = dims[2] > 0 ? dims[2] : DefaultInputSize;
                return (h, w, false);
            }
        }

        return (DefaultInputSize, DefaultInputSize, false);
    }

    private static Rect ClampRoi(Rect roi, int frameWidth, int frameHeight)
    {
        var x = Math.Clamp(roi.X, 0, Math.Max(0, frameWidth - 1));
        var y = Math.Clamp(roi.Y, 0, Math.Max(0, frameHeight - 1));
        var right = Math.Clamp(roi.X + roi.Width, x, frameWidth);
        var bottom = Math.Clamp(roi.Y + roi.Height, y, frameHeight);
        return new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
}
