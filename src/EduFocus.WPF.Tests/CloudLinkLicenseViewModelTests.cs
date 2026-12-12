using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class CloudLinkLicenseViewModelTests
{
    [Fact]
    public async Task RefreshAsync_displays_school_organization_plan_and_manual_refresh_updates_card()
    {
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var linkUseCase = new StubCloudLinkUseCase(now.UtcDateTime);
        var licenseUseCase = new StubLicenseEntitlementUseCase
        {
            Current = new LocalLicenseStatusSnapshot(
                LocalLicenseState.Active,
                "b2b_school_standard",
                "Gói Tập thể Nhà trường (Trường THPT Chuyên Thái Nguyên)",
                "Trường THPT Chuyên Thái Nguyên",
                [
                    DesktopEntitlementCodes.AdvancedAttentionAi,
                    DesktopEntitlementCodes.LiveSnapshot,
                    DesktopEntitlementCodes.RemoteControl,
                    DesktopEntitlementCodes.ExtendedReports
                ],
                now.UtcDateTime,
                now.AddDays(240).UtcDateTime,
                now.AddDays(7).UtcDateTime,
                now.AddDays(10).UtcDateTime,
                now.UtcDateTime)
        };

        var vm = new CloudLinkViewModel(
            linkUseCase,
            new NoOpNotifier(),
            new NoOpClipboard(),
            new NoOpLogger(),
            TimeProvider.System,
            outbox: null,
            licenseEntitlements: licenseUseCase);

        await vm.RefreshAsync();

        vm.IsLinked.Should().BeTrue();
        vm.CanRefreshLicense.Should().BeTrue();
        vm.LicenseBadgeText.Should().Be("Đang hoạt động");
        vm.LicensePlanText.Should().Contain("Trường THPT Chuyên Thái Nguyên");
        vm.HasLicenseSchoolName.Should().BeTrue();
        vm.LicenseSchoolNameText.Should().Contain("Trường THPT Chuyên Thái Nguyên");
        vm.LicenseEntitlementsText.Should().Contain("AI Ánh mắt & Ngáp");

        // Manual refresh switches into offline grace state
        licenseUseCase.Refreshed = licenseUseCase.Current with
        {
            State = LocalLicenseState.GracePeriod,
            WarningCode = "offline_grace_period"
        };

        await vm.RefreshLicenseCommand.ExecuteAsync(null);

        licenseUseCase.RefreshCalls.Should().Be(1);
        vm.LicenseBadgeText.Should().Be("Gia hạn ngoại tuyến");
        vm.HasLicenseWarning.Should().BeTrue();
        vm.LicenseWarningText.Should().Contain("72 giờ");
    }

    private sealed class StubCloudLinkUseCase(DateTime nowUtc) : ICloudLinkUseCase
    {
        public Task<CloudLinkStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new CloudLinkStatusSnapshot(
                IsEnabled: true,
                HasConsent: true,
                ConsentAcceptedAtUtc: nowUtc,
                CloudBaseUrl: "https://cloud.edufocus.vn",
                IsLinked: true,
                FamilyId: Guid.NewGuid(),
                DesktopDeviceId: Guid.NewGuid(),
                LinkedAtUtc: nowUtc,
                LastSyncAtUtc: nowUtc,
                LastError: null,
                ActivePairing: null,
                Devices: [new CloudLinkedDevice(Guid.NewGuid(), "Mobile", "Điện thoại Phụ huynh", "android", false)],
                PendingSyncEvents: 0,
                RemoteStatusChecked: true,
                HasActivitySharingConsent: true,
                ActivitySharingConsentAtUtc: nowUtc));

        public Task AcceptConsentAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevokeConsentAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<CloudPairingInfo> EnableAsync(CloudLinkOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task SetActivitySharingAsync(bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UnlinkAsync(bool deleteCloudData, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubLicenseEntitlementUseCase : ILicenseEntitlementUseCase
    {
        public LocalLicenseStatusSnapshot Current { get; set; } = null!;
        public LocalLicenseStatusSnapshot? Refreshed { get; set; }
        public int RefreshCalls { get; private set; }

        public Task<LocalLicenseStatusSnapshot> GetCurrentStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task<bool> HasEntitlementAsync(string entitlementCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(Current.HasEntitlement(entitlementCode));

        public bool HasCachedEntitlement(string entitlementCode) => Current.HasEntitlement(entitlementCode);

        public Task<LocalLicenseStatusSnapshot> RefreshFromCloudAsync(CancellationToken cancellationToken = default)
        {
            RefreshCalls++;
            Current = Refreshed ?? Current;
            return Task.FromResult(Current);
        }

        public Task RefreshIfDueAsync(TimeSpan refreshInterval, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public void InvalidateCache() { }
    }

    private sealed class NoOpNotifier : ICloudOutboxNotifier
    {
        public void NotifyNewEvent() { }
    }

    private sealed class NoOpClipboard : IClipboardService
    {
        public bool TrySetText(string text) => true;
    }

    private sealed class NoOpLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warning(string category, string message) { }
        public void Error(string category, string message, Exception? exception = null) { }
    }
}
