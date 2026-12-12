using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.WPF.Services;

/// <summary>
/// Captures the active interactive desktop purely in RAM, downscales proportionally
/// to at most <c>1280x720</c>, and encodes JPEG (quality 70) into a memory buffer
/// (<c>ADR-24 §3.3</c>). Zero temporary files are ever written to disk.
/// </summary>
public sealed class WindowsScreenSnapshotCapturer : IScreenSnapshotPort
{
    public const int MaxWidth = 1280;
    public const int MaxHeight = 720;
    public const long JpegQuality = 70L;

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

        var primary = Screen.PrimaryScreen;
        var bounds = primary?.Bounds ?? new Rectangle(0, 0, 1280, 720);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return ScreenSnapshotCaptureResult.Failed();

        try
        {
            using var fullBitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(fullBitmap))
            {
                graphics.CopyFromScreen(
                    bounds.X,
                    bounds.Y,
                    0,
                    0,
                    bounds.Size,
                    CopyPixelOperation.SourceCopy);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var (targetWidth, targetHeight) = ComputeTargetDimensions(bounds.Width, bounds.Height);
            if (targetWidth != bounds.Width || targetHeight != bounds.Height)
            {
                using var scaledBitmap = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb);
                using (var scaledGraphics = Graphics.FromImage(scaledBitmap))
                {
                    scaledGraphics.CompositingMode = CompositingMode.SourceCopy;
                    scaledGraphics.CompositingQuality = CompositingQuality.HighSpeed;
                    scaledGraphics.InterpolationMode = InterpolationMode.Bilinear;
                    scaledGraphics.SmoothingMode = SmoothingMode.HighSpeed;
                    scaledGraphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                    scaledGraphics.DrawImage(fullBitmap, 0, 0, targetWidth, targetHeight);
                }

                return EncodeJpeg(scaledBitmap, targetWidth, targetHeight);
            }

            return EncodeJpeg(fullBitmap, bounds.Width, bounds.Height);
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

    private static ScreenSnapshotCaptureResult EncodeJpeg(Bitmap bitmap, int width, int height)
    {
        using var stream = new MemoryStream(capacity: 96 * 1024);
        if (JpegCodec is not null)
        {
            using var encoderParams = new EncoderParameters(1);
            using var qualityParam = new EncoderParameter(Encoder.Quality, JpegQuality);
            encoderParams.Param[0] = qualityParam;
            bitmap.Save(stream, JpegCodec, encoderParams);
        }
        else
        {
            bitmap.Save(stream, ImageFormat.Jpeg);
        }

        var jpegBytes = stream.ToArray();
        return jpegBytes.Length > 0
            ? ScreenSnapshotCaptureResult.Captured(jpegBytes, width, height)
            : ScreenSnapshotCaptureResult.Failed();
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
