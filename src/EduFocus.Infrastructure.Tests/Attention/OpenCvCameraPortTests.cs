using System.Diagnostics;
using EduFocus.Infrastructure.Attention.Camera;
using EduFocus.Ports.DTOs;
using FluentAssertions;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Tests.Attention;

public sealed class OpenCvCameraPortTests
{
    [Fact]
    public async Task Close_does_not_deadlock_when_TryCapture_is_wedged_and_disposes_source_once_unblocked()
    {
        var captureEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unblockDriver = new ManualResetEventSlim(false);
        var fakeSource = new WedgedCameraSource(captureEntered, unblockDriver);

        var port = new OpenCvCameraPort(
            new StubDeviceCatalog(),
            new CameraPortOptions(),
            _ => fakeSource);

        try
        {
            var openResult = port.Open("cam-0");
            openResult.Success.Should().BeTrue();
            port.IsOpen.Should().BeTrue();

            // Start a capture thread that hangs inside native TryCapture
            var captureTask = Task.Factory.StartNew(
                () => port.CaptureFrame(),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            await captureEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // Close() MUST return immediately without deadlocking on _gate or waiting for TryCapture!
            var sw = Stopwatch.StartNew();
            var closeTask = Task.Run(() => port.Close());
            var finished = await Task.WhenAny(closeTask, Task.Delay(TimeSpan.FromSeconds(2)));
            sw.Stop();

            finished.Should().BeSameAs(closeTask);
            sw.ElapsedMilliseconds.Should().BeLessThan(1000);
            port.IsOpen.Should().BeFalse();
            fakeSource.DisposedCount.Should().Be(0, "native VideoCapture must not be disposed while TryCapture thread is still inside it");

            // Once the wedged USB driver finally unblocks, the last lease reference releases and disposes the source cleanly!
            unblockDriver.Set();
            var captureOutcome = await captureTask.WaitAsync(TimeSpan.FromSeconds(10));
            captureOutcome.Captured.Should().BeFalse();
            fakeSource.DisposedCount.Should().Be(1);
        }
        finally
        {
            unblockDriver.Set();
        }
    }

    private sealed class StubDeviceCatalog : ICameraDeviceCatalog
    {
        public IReadOnlyList<CameraDeviceInfo> ListDevices() =>
            [new CameraDeviceInfo("cam-0", "Integrated Webcam", 0)];
    }

    private sealed class WedgedCameraSource(
        TaskCompletionSource<bool> captureEntered,
        ManualResetEventSlim unblockDriver) : IOpenCvCameraSource
    {
        private int _disposedCount;

        public bool IsOpen { get; private set; }

        public int DisposedCount => Volatile.Read(ref _disposedCount);

        public OpenCvOpenResult Open()
        {
            IsOpen = true;
            return new OpenCvOpenResult(true, 1.0, "msmf", null);
        }

        public bool TryCapture(Mat destination, int flushFrames, out double captureMs, out string? error)
        {
            captureEntered.TrySetResult(true);
            unblockDriver.Wait();
            captureMs = 5000;
            error = "driver-timeout";
            return false;
        }

        public void Dispose()
        {
            IsOpen = false;
            Interlocked.Increment(ref _disposedCount);
        }
    }
}
