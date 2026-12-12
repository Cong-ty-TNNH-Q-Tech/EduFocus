using System.Security.Cryptography;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Services;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention;

/// <summary>
/// Encodes an in-memory BGR24 <see cref="CameraFrame"/> into a compact JPEG
/// (<c>&lt;= 640x480</c>, quality 72) purely in RAM (<c>ADR-24 §3.3</c>). Zeroes the
/// intermediate pixel buffer immediately after encoding and never touches disk.
/// </summary>
public sealed class OpenCvCameraSnapshotEncoder : ICameraSnapshotEncoderPort
{
    public const int MaxWidth = 640;
    public const int MaxHeight = 480;
    public const int JpegQuality = 72;

    public WebcamSnapshotJpegResult EncodeFrameToJpeg(CameraFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.IsDisposed)
            return WebcamSnapshotJpegResult.Failed();

        var pixels = frame.Pixels;
        var requiredBytes = checked(frame.Width * frame.Height * 3);
        if (pixels.Length < requiredBytes)
            return WebcamSnapshotJpegResult.Failed();

        var buffer = new byte[requiredBytes];
        pixels[..requiredBytes].CopyTo(buffer);

        try
        {
            using var source = Mat.FromPixelData(frame.Height, frame.Width, MatType.CV_8UC3, buffer);
            var (targetWidth, targetHeight) = ComputeTargetDimensions(frame.Width, frame.Height);

            if (targetWidth != frame.Width || targetHeight != frame.Height)
            {
                using var resized = new Mat();
                Cv2.Resize(source, resized, new Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Area);
                return EncodeMat(resized, targetWidth, targetHeight);
            }

            return EncodeMat(source, frame.Width, frame.Height);
        }
        catch
        {
            return WebcamSnapshotJpegResult.Failed();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static WebcamSnapshotJpegResult EncodeMat(Mat mat, int width, int height)
    {
        Cv2.ImEncode(
            ".jpg",
            mat,
            out var jpegBytes,
            new ImageEncodingParam(ImwriteFlags.JpegQuality, JpegQuality));

        if (jpegBytes is null || jpegBytes.Length == 0)
            return WebcamSnapshotJpegResult.Failed();

        return WebcamSnapshotJpegResult.Captured(jpegBytes, width, height);
    }

    internal static (int Width, int Height) ComputeTargetDimensions(int width, int height)
    {
        if (width <= MaxWidth && height <= MaxHeight)
            return (width, height);

        var scale = Math.Min((double)MaxWidth / width, (double)MaxHeight / height);
        var targetWidth = Math.Max(1, (int)Math.Round(width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(height * scale));
        return (targetWidth, targetHeight);
    }
}
