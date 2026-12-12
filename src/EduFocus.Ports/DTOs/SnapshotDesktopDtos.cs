namespace EduFocus.Ports.DTOs;

public enum DesktopSnapshotMode
{
    Screen,
    Webcam,
    Both,
}

public sealed record ScreenSnapshotCaptureResult(
    string Status,
    byte[]? JpegBytes,
    int? Width,
    int? Height)
{
    public static ScreenSnapshotCaptureResult Captured(byte[] jpegBytes, int width, int height) =>
        new("ok", jpegBytes, width, height);

    public static ScreenSnapshotCaptureResult Locked() =>
        new("desktop_locked", null, null, null);

    public static ScreenSnapshotCaptureResult Failed() =>
        new("capture_failed", null, null, null);
}

public sealed record WebcamSnapshotJpegResult(
    string Status,
    byte[]? JpegBytes,
    int? Width,
    int? Height)
{
    public static WebcamSnapshotJpegResult Captured(byte[] jpegBytes, int width, int height) =>
        new("ok", jpegBytes, width, height);

    public static WebcamSnapshotJpegResult BusyInOnlineClass() =>
        new("camera_busy_online_class", null, null, null);

    public static WebcamSnapshotJpegResult NoHardware() =>
        new("no_camera_hardware", null, null, null);

    public static WebcamSnapshotJpegResult Failed() =>
        new("capture_failed", null, null, null);
}

public sealed record TrustedSnapshotDeviceDto(
    Guid DeviceId,
    string DisplayName,
    string Platform,
    string ShortFingerprint,
    DateTime PinnedAtUtc,
    bool HasRemoteKeyConflict);

public sealed record StudentSnapshotNotice(
    Guid CommandId,
    DateTime CapturedAtUtc,
    DesktopSnapshotMode Mode,
    bool ScreenCaptured,
    bool WebcamCaptured,
    string RequestedByDeviceName);
