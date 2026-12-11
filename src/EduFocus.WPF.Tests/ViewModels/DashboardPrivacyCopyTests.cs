using EduFocus.Domain.Entities;
using EduFocus.Domain.Reports;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.WPF.Services;
using EduFocus.WPF.Tests.TestSupport;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests.ViewModels;

public sealed class DashboardPrivacyCopyTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 11, 2, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Dashboard_privacy_copy_reflects_cloud_relay_disabled_and_enabled_states()
    {
        var links = new StubCloudLinkRepository();
        var vm = new DashboardViewModel(
            new StubDashboardUseCase(),
            new RecordingLogger(),
            TimeProvider.System,
            cloudLinks: links);

        // State 1: Cloud Relay OFF (default)
        await vm.RefreshAsync();

        vm.IsCloudRelayActive.Should().BeFalse();
        vm.HeroPrivacyPillText.Should().Contain("Cloud Relay đang tắt");
        vm.SessionPrivacyNoteText.Should().Contain("Cloud Relay đang tắt");
        vm.SessionPrivacyNoteText.Should().NotContain("không có dữ liệu nào bị gửi lên mạng");
        vm.PrivacyCardSubtitleText.Should().Contain("Cloud Relay hiện đang tắt");
        vm.PrivacyCardBodyText.Should().Contain("mã hóa và lưu cục bộ");
        vm.PrivacyCardBadgeText.Should().Contain("Cloud Relay đang tắt");

        // State 2: Cloud Relay ON (paired/enabled)
        var activeLink = CloudLink.CreateDefault(NowUtc);
        activeLink.RecordConsent(NowUtc);
        activeLink.BeginPairing(
            "https://cloud.example.com",
            Guid.NewGuid(),
            "ABCD2345",
            "efd_test_token",
            NowUtc.AddMinutes(10),
            NowUtc);
        links.Stored = activeLink;

        await vm.RefreshAsync();

        vm.IsCloudRelayActive.Should().BeTrue();
        vm.HeroPrivacyPillText.Should().Contain("Đã bật Cloud Relay");
        vm.SessionPrivacyNoteText.Should().Contain("đồng bộ qua Cloud Relay");
        vm.PrivacyCardSubtitleText.Should().Contain("đồng bộ tóm tắt qua Cloud Relay");
        vm.PrivacyCardBodyText.Should().Contain("đã bật Cloud Relay");
        vm.PrivacyCardBadgeText.Should().Contain("Cloud Relay đang bật");
    }

    [Fact]
    public void Privacy_notice_subtitle_and_onboarding_footer_use_dynamic_version_without_hardcoded_2_0_0()
    {
        var subtitle = AppVersionInfo.BuildPrivacyNoticeSubtitle(typeof(AppVersionInfo).Assembly);
        var footer = AppVersionInfo.BuildOnboardingFooter(typeof(AppVersionInfo).Assembly);

        subtitle.Should().Contain("Thông báo phiên bản 2.4");
        subtitle.Should().NotStartWith("EduFocus 2.0.0 ·");
        footer.Should().Contain("Windows 10/11");
        footer.Should().NotBe("EduFocus 2.0 · Windows 10/11");
    }

    private sealed class StubDashboardUseCase : IDashboardUseCase
    {
        public Task<DailyStudySummary> GetTodayAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(DailyStudySummary.Empty(new DateOnly(2026, 12, 11)));
    }

    private sealed class StubCloudLinkRepository : ICloudLinkRepository
    {
        public CloudLink? Stored { get; set; }

        public Task<CloudLink?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Stored);

        public Task AddAsync(CloudLink link, CancellationToken cancellationToken = default)
        {
            Stored = link;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(CloudLink link, CancellationToken cancellationToken = default)
        {
            Stored = link;
            return Task.CompletedTask;
        }

        public Task<bool> TryRecordSyncAsync(
            string desktopToken,
            DateTime lastSyncAtUtc,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<bool> TryRecordErrorAsync(
            string desktopToken,
            string? message,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
