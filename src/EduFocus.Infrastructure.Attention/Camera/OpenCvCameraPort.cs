using System.Runtime.InteropServices;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Services;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention.Camera;

/// <summary>
/// OpenCV capture adapter behind <see cref="ICameraPort"/>. The native
/// <see cref="Mat"/> is converted to a managed BGR24 buffer and disposed before
/// the frame is returned, so no native state and no frame bytes leave the
/// process or touch disk.
/// </summary>
public sealed class OpenCvCameraPort : ICameraPort
{
    private readonly ICameraDeviceCatalog _catalog;
    private readonly CameraPortOptions _options;
    private readonly Func<int, IOpenCvCameraSource> _sourceFactory;
    private readonly object _gate = new();

    private CameraSourceLease? _lease;
    private IReadOnlyList<CameraDeviceInfo> _devices = [];
    private string? _activeDeviceId;
    private long _generation;

    public OpenCvCameraPort(ICameraDeviceCatalog catalog, CameraPortOptions options)
        : this(
            catalog,
            options,
            index => new OpenCvCameraSource(index, options.CaptureApi, options.Width, options.Height))
    {
    }

    internal OpenCvCameraPort(
        ICameraDeviceCatalog catalog,
        CameraPortOptions options,
        Func<int, IOpenCvCameraSource> sourceFactory)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _sourceFactory = sourceFactory ?? throw new ArgumentNullException(nameof(sourceFactory));
    }

    public bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                return _lease is { IsAbandoned: false } lease && lease.Source.IsOpen;
            }
        }
    }

    public string? ActiveDeviceId
    {
        get
        {
            lock (_gate)
            {
                return _activeDeviceId;
            }
        }
    }

    public IReadOnlyList<CameraDeviceInfo> ListDevices()
    {
        var devices = _catalog.ListDevices();
        lock (_gate)
        {
            _devices = devices;
            return _devices;
        }
    }

    public CameraOpenResult Open(string? deviceId)
    {
        long openGeneration;
        CameraSourceLease? previousLease;
        lock (_gate)
        {
            previousLease = DetachActiveLeaseLocked();
            openGeneration = ++_generation;
        }

        previousLease?.AbandonAndRelease();

        var devices = _catalog.ListDevices();
        var index = 0;

        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            var match = devices.FirstOrDefault(
                device => string.Equals(device.Id, deviceId, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                lock (_gate)
                    _devices = devices;

                return CameraOpenResult.Failed(
                    CameraFailureKind.NotFound,
                    "The selected camera is not connected.");
            }

            index = match.Index;
        }

        var source = _sourceFactory(index);
        var opened = source.Open();

        if (!opened.Success)
        {
            source.Dispose();
            lock (_gate)
            {
                _devices = devices;
                return CameraOpenResult.Failed(ClassifyOpenFailure(opened.Error), opened.Error);
            }
        }

        CameraSourceLease? supersededLease = null;
        string? resolvedActiveId;
        lock (_gate)
        {
            _devices = devices;

            if (openGeneration != _generation)
            {
                supersededLease = new CameraSourceLease(source);
                resolvedActiveId = null;
            }
            else
            {
                _lease = new CameraSourceLease(source);
                _activeDeviceId = deviceId ?? devices.FirstOrDefault(device => device.Index == index)?.Id;
                resolvedActiveId = _activeDeviceId;
            }
        }

        if (supersededLease is not null)
        {
            supersededLease.AbandonAndRelease();
            return CameraOpenResult.Failed(
                CameraFailureKind.Disconnected,
                "The camera open was cancelled.");
        }

        return CameraOpenResult.Opened(resolvedActiveId);
    }

    public CameraCaptureResult CaptureFrame()
    {
        CameraSourceLease? lease;
        lock (_gate)
        {
            lease = _lease;
            if (lease is null || !lease.TryAcquire())
            {
                return CameraCaptureResult.Unavailable(
                    CameraFailureKind.Disconnected,
                    "The camera is not open.");
            }
        }

        var enteredCapture = false;
        try
        {
            enteredCapture = Monitor.TryEnter(lease.CaptureGate);
            if (!enteredCapture)
            {
                return CameraCaptureResult.Unavailable(
                    CameraFailureKind.Busy,
                    "camera-capture-in-progress");
            }

            if (lease.IsAbandoned || !lease.Source.IsOpen)
            {
                return CameraCaptureResult.Unavailable(
                    CameraFailureKind.Disconnected,
                    "The camera is not open.");
            }

            using var mat = new Mat();

            if (!lease.Source.TryCapture(mat, _options.FlushFrames, out _, out var error) || mat.Empty())
            {
                var failure = string.Equals(error, "camera-not-open", StringComparison.Ordinal) || lease.IsAbandoned
                    ? CameraFailureKind.Disconnected
                    : CameraFailureKind.Unknown;

                return CameraCaptureResult.Unavailable(failure, error ?? "frame-read-failed");
            }

            return CameraCaptureResult.Success(CopyToManagedFrame(mat));
        }
        catch (Exception ex)
        {
            return CameraCaptureResult.Unavailable(CameraFailureKind.Unknown, ex.Message);
        }
        finally
        {
            if (enteredCapture)
            {
                Monitor.Exit(lease.CaptureGate);
            }

            lease.Release();
        }
    }

    public void Close()
    {
        CameraSourceLease? previousLease;
        lock (_gate)
        {
            _generation++;
            previousLease = DetachActiveLeaseLocked();
        }

        previousLease?.AbandonAndRelease();
    }

    public void Dispose() => Close();

    private CameraSourceLease? DetachActiveLeaseLocked()
    {
        var lease = _lease;
        _lease = null;
        _activeDeviceId = null;
        return lease;
    }

    private sealed class CameraSourceLease(IOpenCvCameraSource source)
    {
        private int _refCount = 1;
        private int _abandoned;

        public IOpenCvCameraSource Source { get; } = source;

        public object CaptureGate { get; } = new();

        public bool IsAbandoned => Volatile.Read(ref _abandoned) != 0;

        public bool TryAcquire()
        {
            while (true)
            {
                if (IsAbandoned)
                    return false;

                var current = Volatile.Read(ref _refCount);
                if (current <= 0)
                    return false;

                if (Interlocked.CompareExchange(ref _refCount, current + 1, current) == current)
                {
                    if (IsAbandoned)
                    {
                        Release();
                        return false;
                    }

                    return true;
                }
            }
        }

        public void AbandonAndRelease()
        {
            if (Interlocked.Exchange(ref _abandoned, 1) == 0)
            {
                Release();
            }
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                try
                {
                    Source.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    private CameraFailureKind ClassifyOpenFailure(string? error)
    {
        if (!string.IsNullOrWhiteSpace(error))
        {
            if (Contains(error, "access") || Contains(error, "denied") || Contains(error, "permission"))
                return CameraFailureKind.PermissionDenied;
            if (Contains(error, "busy") || Contains(error, "in use") || Contains(error, "used by another"))
                return CameraFailureKind.Busy;
            if (Contains(error, "not found") || Contains(error, "no device"))
                return CameraFailureKind.NotFound;
        }

        // OpenCV usually reports a bare open failure. No enumerated device means
        // the camera is disconnected; otherwise the device is present but could
        // not be opened, which in practice means another application holds it.
        return _devices.Count == 0 ? CameraFailureKind.NotFound : CameraFailureKind.Busy;
    }

    private static bool Contains(string value, string fragment) =>
        value.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    private static CameraFrame CopyToManagedFrame(Mat mat)
    {
        Mat? converted = null;

        try
        {
            var bgr = mat;

            if (mat.Type() != MatType.CV_8UC3)
            {
                if (mat.Depth() != MatType.CV_8U)
                    throw new InvalidOperationException($"Unsupported camera pixel depth: {mat.Type()}.");

                converted = new Mat();

                if (mat.Channels() == 4)
                    Cv2.CvtColor(mat, converted, ColorConversionCodes.BGRA2BGR);
                else if (mat.Channels() == 1)
                    Cv2.CvtColor(mat, converted, ColorConversionCodes.GRAY2BGR);
                else
                    throw new InvalidOperationException($"Unsupported camera pixel format: {mat.Type()}.");

                bgr = converted;
            }

            if (bgr.Type() != MatType.CV_8UC3)
                throw new InvalidOperationException($"Unsupported converted pixel format: {bgr.Type()}.");

            var width = bgr.Cols;
            var height = bgr.Rows;
            var buffer = new byte[checked(width * height * 3)];

            if (bgr.IsContinuous())
            {
                Marshal.Copy(bgr.Data, buffer, 0, buffer.Length);
            }
            else
            {
                var rowBytes = width * 3;

                for (var row = 0; row < height; row++)
                    Marshal.Copy(bgr.Ptr(row), buffer, row * rowBytes, rowBytes);
            }

            return new CameraFrame(width, height, buffer);
        }
        finally
        {
            converted?.Dispose();
        }
    }
}
