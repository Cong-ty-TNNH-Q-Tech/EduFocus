using EduFocus.Service.Hosting;
using FluentAssertions;

namespace EduFocus.Service.Tests;

public sealed class WindowsServiceHostTests
{
    [Fact]
    public async Task AdvancePendingCheckpointsAsync_emits_incrementing_checkpoints_during_long_startup()
    {
        WindowsServiceHost.WaitHintMs.Should().BeGreaterThanOrEqualTo(45_000);

        var reported = new List<uint>();
        var checkpoint = 2u;
        using var cts = new CancellationTokenSource();

        var loop = WindowsServiceHost.AdvancePendingCheckpointsAsync(
            TimeSpan.FromMilliseconds(20),
            shouldReport: () => true,
            reportCheckpoint: next =>
            {
                lock (reported)
                {
                    reported.Add(next);
                    if (reported.Count >= 3)
                        cts.Cancel();
                }
            },
            nextCheckpoint: () => Interlocked.Increment(ref checkpoint),
            cts.Token);

        await loop.WaitAsync(TimeSpan.FromSeconds(5));

        reported.Should().HaveCountGreaterThanOrEqualTo(3);
        reported.Take(3).Should().Equal(3u, 4u, 5u);
    }

    [Fact]
    public async Task AdvancePendingCheckpointsAsync_stops_reporting_when_stop_is_requested()
    {
        var reported = new List<uint>();
        var checkpoint = 1u;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));

        await WindowsServiceHost.AdvancePendingCheckpointsAsync(
            TimeSpan.FromMilliseconds(20),
            shouldReport: () => false,
            reportCheckpoint: reported.Add,
            nextCheckpoint: () => Interlocked.Increment(ref checkpoint),
            cts.Token);

        reported.Should().BeEmpty();
    }
}
