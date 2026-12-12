using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Reports;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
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

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(AuditEventType eventType, DateTime fromUtc, int limit, DateTime? afterCreatedAtUtc, AuditLogId? afterId, CancellationToken cancellationToken = default) =>
            ListByTypeSinceAsync(eventType, fromUtc, limit, cancellationToken);
    }
}
