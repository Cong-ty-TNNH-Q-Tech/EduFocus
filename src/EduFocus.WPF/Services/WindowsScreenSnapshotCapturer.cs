using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.WPF.Services;

/// <summary>
/// Captures the active interactive virtual desktop (all monitors) purely in RAM,
/// downscales proportionally to at most <c>1280x720</c>, and encodes JPEG (quality 70)
/// into a zeroed memory buffer (<c>ADR-24 §3.3</c>, <c>INV-SNAP-01</c>).
/// Zero temporary files are ever written to disk.
/// </summary>
public sealed class WindowsScreenSnapshotCapturer : IScreenSnapshotPort
{
    public const int MaxWidth = 1280;
    public const int MaxHeight = 720;
    public const long JpegQuality = 70L;
    public const int MaxScreenJpegBytes = 240 * 1024;

    private static readonly long[] QualityLadder = [70L, 55L, 42L, 30L, 22L];
    private static readonly double[] ScaleLadder = [1.0, 0.78, 0.60];

    private static readonly ImageCodecInfo? JpegCodec = Array.Find(
        ImageCodecInfo.GetImageEncoders(),
        static codec => codec.FormatID == ImageFormat.Jpeg.Guid);

    public Task<ScreenSnapshotCaptureResult> CaptureScreenJpegAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() => CaptureCore(cancellationToken), cancellationToken);
    }

    private static ScreenSnapshotCaptureResult CaptureCore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bounds = ResolveCaptureBounds(SystemInformation.VirtualScreen, Screen.PrimaryScreen?.Bounds);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return ScreenSnapshotCaptureResult.Failed();

        try
        {
            using var fullBitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(fullBitmap))
            {
                graphics.CopyFromScreen(
                    bounds.Left,
                    bounds.Top,
                    0,
                    0,
                    bounds.Size,
                    CopyPixelOperation.SourceCopy);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return EncodeAdaptiveJpeg(fullBitmap, MaxWidth, MaxHeight, MaxScreenJpegBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is Win32Exception or ExternalException)
        {
            // UAC secure desktop, Winlogon lock screen, or disconnected RDP session.
            return ScreenSnapshotCaptureResult.Locked();
        }
        catch
        {
            return ScreenSnapshotCaptureResult.Failed();
        }
    }

    public static ScreenSnapshotCaptureResult EncodeAdaptiveJpeg(
        Bitmap sourceBitmap,
        int maxWidth = MaxWidth,
        int maxHeight = MaxHeight,
        int maxBytes = MaxScreenJpegBytes)
    {
        ArgumentNullException.ThrowIfNull(sourceBitmap);
        if (sourceBitmap.Width <= 0 || sourceBitmap.Height <= 0 || maxBytes <= 0)
            return ScreenSnapshotCaptureResult.Failed();

        var (baseWidth, baseHeight) = ComputeTargetDimensions(sourceBitmap.Width, sourceBitmap.Height, maxWidth, maxHeight);

        foreach (var scaleFactor in ScaleLadder)
        {
            var targetWidth = Math.Max(1, (int)Math.Round(baseWidth * scaleFactor));
            var targetHeight = Math.Max(1, (int)Math.Round(baseHeight * scaleFactor));

            if (targetWidth != sourceBitmap.Width || targetHeight != sourceBitmap.Height)
            {
                using var scaledBitmap = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb);
                using (var scaledGraphics = Graphics.FromImage(scaledBitmap))
                {
                    scaledGraphics.CompositingMode = CompositingMode.SourceCopy;
                    scaledGraphics.CompositingQuality = CompositingQuality.HighSpeed;
                    scaledGraphics.InterpolationMode = InterpolationMode.Bilinear;
                    scaledGraphics.SmoothingMode = SmoothingMode.HighSpeed;
                    scaledGraphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                    scaledGraphics.DrawImage(sourceBitmap, 0, 0, targetWidth, targetHeight);
                }

                if (TryEncodeWithinBudget(scaledBitmap, maxBytes, out var scaledJpeg))
                {
                    return ScreenSnapshotCaptureResult.Captured(scaledJpeg, targetWidth, targetHeight);
                }
            }
            else
            {
                if (TryEncodeWithinBudget(sourceBitmap, maxBytes, out var directJpeg))
                {
                    return ScreenSnapshotCaptureResult.Captured(directJpeg, targetWidth, targetHeight);
                }
            }
        }

        return ScreenSnapshotCaptureResult.Failed();
    }

    private static bool TryEncodeWithinBudget(Bitmap bitmap, int maxBytes, out byte[] jpegBytes)
    {
        foreach (var quality in QualityLadder)
        {
            var candidate = EncodeSingleJpeg(bitmap, quality);
            if (candidate.Length > 0 && candidate.Length <= maxBytes)
            {
                jpegBytes = candidate;
                return true;
            }

            if (candidate.Length > 0)
                CryptographicOperations.ZeroMemory(candidate);

            if (JpegCodec is null)
                break;
        }

        jpegBytes = [];
        return false;
    }

    private static byte[] EncodeSingleJpeg(Bitmap bitmap, long quality)
    {
        using var stream = new MemoryStream(capacity: 96 * 1024);
        try
        {
            if (JpegCodec is not null)
            {
                using var encoderParams = new EncoderParameters(1);
                using var qualityParam = new EncoderParameter(Encoder.Quality, quality);
                encoderParams.Param[0] = qualityParam;
                bitmap.Save(stream, JpegCodec, encoderParams);
            }
            else
            {
                bitmap.Save(stream, ImageFormat.Jpeg);
            }

            return ExtractAndZeroStreamBytes(stream);
        }
        finally
        {
            ZeroExposableStreamBuffer(stream);
        }
    }

    public static byte[] ExtractAndZeroStreamBytes(MemoryStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var bytes = stream.ToArray();
        ZeroExposableStreamBuffer(stream);
        return bytes;
    }

    private static void ZeroExposableStreamBuffer(MemoryStream stream)
    {
        if (stream.TryGetBuffer(out var segment) && segment.Array is not null)
        {
            CryptographicOperations.ZeroMemory(segment.Array);
        }
    }

    public static Rectangle ResolveCaptureBounds(Rectangle virtualScreen, Rectangle? primaryScreen)
    {
        if (virtualScreen.Width > 0 && virtualScreen.Height > 0)
            return virtualScreen;

        if (primaryScreen is { Width: > 0, Height: > 0 } primary)
            return primary;

        return new Rectangle(0, 0, MaxWidth, MaxHeight);
    }

    public static (int Width, int Height) ComputeTargetDimensions(
        int width,
        int height,
        int maxWidth = MaxWidth,
        int maxHeight = MaxHeight)
    {
        if (width <= maxWidth && height <= maxHeight)
            return (width, height);

        var scale = Math.Min((double)maxWidth / width, (double)maxHeight / height);
        var targetWidth = Math.Max(1, (int)Math.Round(width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(height * scale));
        return (targetWidth, targetHeight);
    }
}
