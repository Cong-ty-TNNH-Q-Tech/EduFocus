using System.Drawing;
using System.IO;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Reports;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.WPF.Services;
using EduFocus.WPF.Tests.TestSupport;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class LiveSnapshotTransparencyAndConsentTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 12, 7, 15, 0, DateTimeKind.Utc);

    [Fact]
    public void ProtectionStatusViewModel_formats_and_dismisses_student_snapshot_transparency_banner()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(NowUtc));
        var vm = new ProtectionStatusViewModel(
            new StubProtectionUseCase(),
            new RecordingLogger(),
            time);

        vm.HasSnapshotNotice.Should().BeFalse();

        vm.NotifySnapshotCaptured(new StudentSnapshotNotice(
            Guid.NewGuid(),
            NowUtc,
            DesktopSnapshotMode.Both,
            ScreenCaptured: true,
            WebcamCaptured: true,
            RequestedByDeviceName: "iPhone của Bố"));

        vm.HasSnapshotNotice.Should().BeTrue();
        vm.SnapshotNoticeText.Should().Contain("Phụ huynh vừa xem ảnh nhanh trạng thái học tập");
        vm.SnapshotNoticeText.Should().Contain("Màn hình & Webcam");
        vm.SnapshotNoticeText.Should().Contain("iPhone của Bố");
        vm.SnapshotNoticeText.Should().Contain("mã hóa đầu-cuối");

        vm.DismissSnapshotNoticeCommand.Execute(null);
        vm.HasSnapshotNotice.Should().BeFalse();
        vm.SnapshotNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task CloudLinkViewModel_toggles_independent_screen_and_webcam_consents_and_approves_rotated_key()
    {
        var mobileId = Guid.NewGuid();
        var fakeLinks = new FakeCloudLinkUseCase
        {
            Snapshot = CloudTestData.Linked(NowUtc) with
            {
                TrustedSnapshotDevices =
                [
                    new TrustedSnapshotDeviceDto(
                        mobileId,
                        "Pixel 9 Phụ huynh",
                        "android",
                        "A1B2C3D4E5F6",
                        NowUtc,
                        HasRemoteKeyConflict: true)
                ]
            }
        };

        var vm = new CloudLinkViewModel(
            fakeLinks,
            new FakeCloudOutboxNotifier(),
            new FakeClipboardService(),
            new RecordingLogger(),
            new ManualTimeProvider(new DateTimeOffset(NowUtc)));

        await vm.RefreshAsync();
        vm.ScreenSnapshotConsent.Should().BeFalse();
        vm.WebcamSnapshotConsent.Should().BeFalse();
        vm.HasTrustedSnapshotDevices.Should().BeTrue();
        vm.HasSnapshotKeyConflict.Should().BeTrue();

        await vm.ToggleScreenSnapshotConsentCommand.ExecuteAsync(null);
        vm.ScreenSnapshotConsent.Should().BeTrue();
        vm.WebcamSnapshotConsent.Should().BeFalse();
        fakeLinks.LastSnapshotConsent.Should().Be((true, false));

        await vm.ToggleWebcamSnapshotConsentCommand.ExecuteAsync(null);
        vm.ScreenSnapshotConsent.Should().BeTrue();
        vm.WebcamSnapshotConsent.Should().BeTrue();
        fakeLinks.LastSnapshotConsent.Should().Be((true, true));

        await vm.ApproveTrustedDeviceKeyCommand.ExecuteAsync(mobileId);
        fakeLinks.LastApprovedTrustedDeviceId.Should().Be(mobileId);
        vm.HasSnapshotKeyConflict.Should().BeFalse();
    }

    [Fact]
    public async Task DashboardViewModel_exposes_student_snapshot_consent_summary_and_todays_access_count()
    {
        var link = CloudLink.CreateDefault(NowUtc);
        link.RecordConsent(NowUtc);
        link.BeginPairing("https://cloud.edufocus.test", Guid.NewGuid(), "ABCD2345", "efd_tok", NowUtc.AddMinutes(10), NowUtc);
        link.CompletePairing(Guid.NewGuid(), Guid.NewGuid(), NowUtc, NowUtc);
        link.SetSnapshotConsent(screenEnabled: true, webcamEnabled: false, NowUtc);

        var linksRepo = new SingleLinkRepo(link);
        var auditsRepo = new InMemoryAudits();
        await auditsRepo.AddAsync(AuditLog.Record(
            AuditActor.Parent,
            AuditEventType.RemoteSnapshotCaptured,
            "Captured snapshot",
            NowUtc,
            "{\"mode\":\"Screen\"}"));

        var vm = new DashboardViewModel(
            new StubDashboardUseCase(),
            new RecordingLogger(),
            new ManualTimeProvider(new DateTimeOffset(NowUtc)),
            cloudLinks: linksRepo,
            auditLogs: auditsRepo);

        await vm.RefreshAsync();

        vm.HasLiveSnapshotConsent.Should().BeTrue();
        vm.SnapshotPrivacySummaryText.Should().Contain("Màn hình");
        vm.SnapshotPrivacySummaryText.Should().Contain("Webcam đang tắt");
        vm.TodaySnapshotAccessText.Should().Contain("1 lượt");
    }

    [Fact]
    public async Task DashboardViewModel_counts_beyond_fifty_snapshots_and_handles_midnight_dst_gap_without_throwing()
    {
        // Custom timezone where 00:00:00 -> 01:00:00 springs forward on the first Sunday of November (2026-11-01).
        var dstZone = TimeZoneInfo.CreateCustomTimeZone(
            "Test-Midnight-DST",
            TimeSpan.FromHours(-3),
            "Test Midnight DST",
            "Test Standard",
            "Test Daylight",
            [
                TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                    new DateTime(2020, 1, 1),
                    new DateTime(2035, 12, 31),
                    TimeSpan.FromHours(1),
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(
                        new DateTime(1, 1, 1, 0, 0, 0),
                        month: 11,
                        week: 1,
                        DayOfWeek.Sunday),
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(
                        new DateTime(1, 1, 1, 0, 0, 0),
                        month: 2,
                        week: 3,
                        DayOfWeek.Sunday))
            ]);

        // 2026-11-01 00:30 local is invalid; at 12:00 UTC local time is 10:00 DST (UTC-2) on 2026-11-01,
        // and local midnight 2026-11-01 00:00:00 is inside the nonexistent DST spring-forward gap!
        var dstDayUtc = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        dstZone.IsInvalidTime(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Unspecified)).Should().BeTrue();

        var link = CloudLink.CreateDefault(dstDayUtc);
        link.RecordConsent(dstDayUtc);
        link.BeginPairing("https://cloud.edufocus.test", Guid.NewGuid(), "ABCD2345", "efd_tok", dstDayUtc.AddMinutes(10), dstDayUtc);
        link.CompletePairing(Guid.NewGuid(), Guid.NewGuid(), dstDayUtc, dstDayUtc);
        link.SetSnapshotConsent(screenEnabled: true, webcamEnabled: true, dstDayUtc);

        var auditsRepo = new InMemoryAudits();
        DateTime latestCaptureUtc = dstDayUtc;
        for (var i = 1; i <= 65; i++)
        {
            latestCaptureUtc = new DateTime(2026, 11, 1, 4, 0, 0, DateTimeKind.Utc).AddMinutes(i);
            await auditsRepo.AddAsync(AuditLog.Record(
                AuditActor.Parent,
                AuditEventType.RemoteSnapshotCaptured,
                $"Captured #{i}",
                latestCaptureUtc,
                "{\"mode\":\"Both\"}"));
        }

        var expectedLatestLocal = TimeZoneInfo.ConvertTimeFromUtc(latestCaptureUtc, dstZone);
        var vm = new DashboardViewModel(
            new StubDashboardUseCase(),
            new RecordingLogger(),
            new ManualTimeProvider(new DateTimeOffset(dstDayUtc), dstZone),
            cloudLinks: new SingleLinkRepo(link),
            auditLogs: auditsRepo);

        await vm.RefreshAsync();

        vm.HasError.Should().BeFalse();
        vm.TodaySnapshotAccessText.Should().Contain("65 lượt");
        vm.TodaySnapshotAccessText.Should().Contain($"{expectedLatestLocal:HH:mm}");
    }

    [Fact]
    public void WindowsScreenSnapshotCapturer_resolves_multi_monitor_virtual_screen_and_zeroes_memory_stream_buffer()
    {
        var multiMonitorVirtual = new Rectangle(-1920, -120, 3840, 1200);
        var primary = new Rectangle(0, 0, 1920, 1080);

        var resolved = WindowsScreenSnapshotCapturer.ResolveCaptureBounds(multiMonitorVirtual, primary);
        resolved.Should().Be(multiMonitorVirtual);

        var (scaledW, scaledH) = WindowsScreenSnapshotCapturer.ComputeTargetDimensions(resolved.Width, resolved.Height);
        scaledW.Should().BeLessThanOrEqualTo(WindowsScreenSnapshotCapturer.MaxWidth);
        scaledH.Should().BeLessThanOrEqualTo(WindowsScreenSnapshotCapturer.MaxHeight);
        scaledW.Should().Be(1280);
        scaledH.Should().Be(400);

        using var stream = new MemoryStream(capacity: 256);
        var secretJpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x11, 0x22, 0x33, 0x44, 0xFF, 0xD9 };
        stream.Write(secretJpegBytes, 0, secretJpegBytes.Length);

        var extracted = WindowsScreenSnapshotCapturer.ExtractAndZeroStreamBytes(stream);
        extracted.Should().Equal(secretJpegBytes);
        stream.GetBuffer().Should().OnlyContain(b => b == 0);

        // High-entropy 1920x1080 bitmap adaptively steps down quality/scale so output stays <= 240 KB budget (#233):
        using var noisyBitmap = new Bitmap(1920, 1080, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        var rect = new Rectangle(0, 0, noisyBitmap.Width, noisyBitmap.Height);
        var bmpData = noisyBitmap.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, noisyBitmap.PixelFormat);
        try
        {
            var noisyBytes = new byte[Math.Abs(bmpData.Stride) * noisyBitmap.Height];
            var rng = new Random(20261213);
            rng.NextBytes(noisyBytes);
            System.Runtime.InteropServices.Marshal.Copy(noisyBytes, 0, bmpData.Scan0, noisyBytes.Length);
        }
        finally
        {
            noisyBitmap.UnlockBits(bmpData);
        }

        var adaptive = WindowsScreenSnapshotCapturer.EncodeAdaptiveJpeg(noisyBitmap);
        adaptive.Status.Should().Be("ok");
        adaptive.JpegBytes.Should().NotBeNull();
        adaptive.JpegBytes!.Length.Should().BeLessThanOrEqualTo(WindowsScreenSnapshotCapturer.MaxScreenJpegBytes);
        adaptive.JpegBytes[0].Should().Be(0xFF);
        adaptive.JpegBytes[1].Should().Be(0xD8);
    }

    private sealed class StubProtectionUseCase : IProtectionUseCase
    {
        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionStatus(true, NowUtc, true));
        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class StubDashboardUseCase : IDashboardUseCase
    {
        public Task<DailyStudySummary> GetTodayAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(DailyStudySummary.Empty(new DateOnly(2026, 12, 12)));
    }

    private sealed class SingleLinkRepo(CloudLink link) : ICloudLinkRepository
    {
        public Task<CloudLink?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult<CloudLink?>(link);
        public Task AddAsync(CloudLink item, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(CloudLink item, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TryRecordSyncAsync(string desktopToken, DateTime lastSyncAtUtc, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> TryRecordErrorAsync(string desktopToken, string? message, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class InMemoryAudits : IAuditLogRepository
    {
        private readonly List<AuditLog> _logs = [];
        public Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken = default)
        {
            _logs.Add(auditLog);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(AuditEventType eventType, DateTime fromUtc, int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditLog>>(_logs.Where(l => l.EventType == eventType && l.CreatedAtUtc >= fromUtc).Take(limit).ToList());

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(AuditEventType eventType, DateTime fromUtc, int limit, DateTime? afterCreatedAtUtc, AuditLogId? afterId, CancellationToken cancellationToken = default)
        {
            var filtered = _logs
                .Where(l => l.EventType == eventType && l.OccurredAtUtc >= fromUtc)
                .OrderBy(l => l.CreatedAtUtc)
                .ThenBy(l => l.Id)
                .AsEnumerable();
            if (afterCreatedAtUtc is { } cursorTime && afterId is { } cursorId)
            {
                filtered = filtered.Where(l =>
                    l.CreatedAtUtc > cursorTime
                    || (l.CreatedAtUtc == cursorTime && l.Id.CompareTo(cursorId) > 0));
            }

            return Task.FromResult<IReadOnlyList<AuditLog>>(filtered.Take(limit).ToList());
        }
    }
}
