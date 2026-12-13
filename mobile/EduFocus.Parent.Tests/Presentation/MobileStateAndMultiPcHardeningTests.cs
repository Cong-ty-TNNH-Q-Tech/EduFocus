using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class MobileStateAndMultiPcHardeningTests
{
    [Fact]
    public async Task Android_offset_timezones_normalize_cleanly_and_Preferences_preserve_and_sync_family_TimeZoneId()
    {
        // 1. Offset-only Android timezone IDs ("GMT+07:00", "UTC+8", "GMT-05:00") normalize safely:
        Assert.Null(FamilyCalendar.TryNormalizeIanaForClaim("GMT+07:00"));
        Assert.Null(FamilyCalendar.TryNormalizeIanaForClaim("UTC+08:00"));
        Assert.Equal("Asia/Ho_Chi_Minh", FamilyCalendar.NormalizeIanaOrFallback("GMT+07:00"));
        Assert.Equal("Etc/GMT-8", FamilyCalendar.NormalizeIanaOrFallback("UTC+08:00"));
        Assert.Equal("Etc/GMT+5", FamilyCalendar.NormalizeIanaOrFallback("GMT-05:00"));

        // 2. QuietHoursOnboardingViewModel preserves server Family.TimeZoneId even when phone uses a synthetic GMT+09:00 zone,
        // and syncs updated TimeZoneId back to AppState.TimeZone and ParentSettingsStore.TimeZoneId:
        var customPhoneZone = TimeZoneInfo.CreateCustomTimeZone(
            "GMT+09:00",
            TimeSpan.FromHours(9),
            "GMT+09:00",
            "GMT+09:00");
        var kv = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(kv);
        var state = new AppState { IsLinked = true, FamilyId = Guid.NewGuid(), TimeZone = null };
        var session = new SessionExpiryService(new MemoryTokenStore("efm_tok"), state, settings, new ParentDataCache(kv));
        var data = new FakeParentDataService
        {
            PreferencesResult = FakeParentDataService.DefaultPreferences() with { TimeZoneId = "Asia/Ho_Chi_Minh" },
        };

        var onboarding = new QuietHoursOnboardingViewModel(data, settings, state, session, customPhoneZone);
        await onboarding.InitializeAsync();
        Assert.Equal("Asia/Ho_Chi_Minh", onboarding.TimeZoneId);
        Assert.Equal("Asia/Ho_Chi_Minh", state.TimeZone);
        Assert.Equal("Asia/Ho_Chi_Minh", settings.TimeZoneId);

        await onboarding.SaveAndContinueCommand.ExecuteAsync(null);
        Assert.Single(data.PreferenceUpdates);
        Assert.Equal("Asia/Ho_Chi_Minh", data.PreferenceUpdates[0].TimeZoneId);
        Assert.True(settings.QuietHoursOnboardingDone);

        // 3. NotificationPreferencesViewModel also syncs server TimeZoneId back to AppState & ParentSettingsStore:
        state.TimeZone = "Etc/UTC";
        settings.TimeZoneId = "Etc/UTC";
        var prefsVm = new NotificationPreferencesViewModel(data, state, session, settings);
        await prefsVm.LoadAsync();
        Assert.Equal("Asia/Ho_Chi_Minh", state.TimeZone);
        Assert.Equal("Asia/Ho_Chi_Minh", settings.TimeZoneId);

        // 4. PairingService maps HTTP 400 invalid_time_zone to Configuration instead of misreporting InvalidCode:
        var stubApi = new ThrowingClaimApiClient(new CloudApiException(400, "invalid_time_zone", "Múi giờ không hợp lệ."));
        var pairingSvc = new PairingService(
            stubApi,
            new MemoryTokenStore(),
            new AppState(),
            new ParentSettingsStore(new FakeKeyValueStore()),
            new ParentDataCache(new FakeKeyValueStore()));
        var ex = await Assert.ThrowsAsync<PairingException>(() =>
            pairingSvc.ClaimAsync(
                new PairingClaim("ABCD2345", "https://cloud.edufocus.test", null),
                new MobileDeviceIdentity("Phone", "android", "1.0", "GMT+07:00"),
                replaceExisting: false));
        Assert.Equal(PairingFailure.Configuration, ex.Failure);
        Assert.DoesNotContain("hết hạn", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SubscriptionStateStore_RefreshAsync_discards_stale_response_after_family_switch_or_unlink()
    {
        var familyA = Guid.NewGuid();
        var familyB = Guid.NewGuid();
        var state = new AppState();
        state.BeginLinkTransition();
        state.CommitLinkTransition("https://cloud.edufocus.test", familyA, Guid.NewGuid(), "Asia/Ho_Chi_Minh", "PC A");

        var gateA = new TaskCompletionSource<FamilySubscriptionStatusDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var billing = new ControlledBillingService(async () =>
        {
            enteredA.TrySetResult(true);
            return await gateA.Task;
        });

        using var store = new SubscriptionStateStore(billing, state);
        var refreshATask = store.RefreshAsync();
        await enteredA.Task;

        // Switch link atomically to Family B and seed Family B's active subscription BEFORE Family A's HTTP call returns:
        state.BeginLinkTransition();
        state.CommitLinkTransition("https://cloud.edufocus.test", familyB, Guid.NewGuid(), "Asia/Ho_Chi_Minh", "PC B");
        var statusB = new FamilySubscriptionStatusDto(
            familyB,
            "FAMILY_YEARLY",
            "Gói Gia đình 1 Năm",
            SubscriptionStatusCode.Active,
            SubscriptionSourceCode.VietQrPayOs,
            DateTimeOffset.UtcNow.AddDays(-5),
            DateTimeOffset.UtcNow.AddDays(360),
            DateTimeOffset.UtcNow.AddDays(363),
            null,
            null,
            EntitlementCodes.AllPro,
            3,
            3,
            DateTimeOffset.UtcNow);
        store.Apply(statusB);

        // Late expired response for Family A arrives: MUST NOT overwrite Family B's active subscription!
        gateA.TrySetResult(new FamilySubscriptionStatusDto(
            familyA,
            SubscriptionPlanCodes.ExpiredUnlicensed,
            "Hết hạn",
            SubscriptionStatusCode.Expired,
            SubscriptionSourceCode.Trial,
            DateTimeOffset.UtcNow.AddDays(-20),
            DateTimeOffset.UtcNow.AddDays(-6),
            DateTimeOffset.UtcNow.AddDays(-3),
            null,
            null,
            [],
            1,
            1,
            DateTimeOffset.UtcNow));

        await refreshATask;
        Assert.Equal(familyB, store.CurrentStatus?.FamilyId);
        Assert.False(store.IsPaywallRequired);
    }

    [Fact]
    public async Task OverviewViewModel_preempts_in_flight_load_on_family_switch_and_NotificationBadgeService_reacts_to_live_push()
    {
        var familyA = Guid.NewGuid();
        var familyB = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 12, 13);

        var kv = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(kv);
        var cache = new ParentDataCache(kv, () => now);
        var state = new AppState { IsLinked = true, FamilyId = familyA, TimeZone = "Asia/Ho_Chi_Minh" };
        var session = new SessionExpiryService(new MemoryTokenStore("efm_tok"), state, settings, cache);
        var pushHub = new PushEventHub();

        var enteredFamilyA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = new FakeParentDataService();
        var callCount = 0;
        data.DailyHandler = async (_, _, ct) =>
        {
            var idx = Interlocked.Increment(ref callCount);
            if (idx == 1)
            {
                enteredFamilyA.TrySetResult(true);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
                return [TestSummaries.Daily(today, studySeconds: 600)];
            }

            return [TestSummaries.Daily(today, studySeconds: 7200)];
        };

        using var badge = new NotificationBadgeService(data, cache, state, settings, pushHub);
        var overview = new OverviewViewModel(data, cache, state, session, () => now, badge);

        var loadA = overview.LoadAsync();
        await enteredFamilyA.Task;
        Assert.True(overview.IsLoading);

        // Switch active family while Family A load is still running -> LoadAsync MUST NOT early-return!
        state.FamilyId = familyB;
        await overview.LoadAsync();
        await loadA;

        Assert.True(overview.HasSummary);
        Assert.Equal(VietnameseFormat.Duration(7200), overview.StudyTimeText);
        Assert.False(overview.IsLoading);

        // Live alert push updates unread badge immediately even without navigating:
        data.NotificationPages.Clear();
        data.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification(NotificationKind.AttentionAlert, createdAt: now.AddMinutes(1))],
            null));
        Assert.Equal(0, badge.UnreadCount);

        pushHub.Publish(new PushNotificationPayload(
            PushNotificationType.AttentionAlert,
            "attention_alert",
            today,
            "dedupe-attn-1",
            Guid.NewGuid().ToString("D"),
            "distracted"));
        await Task.Delay(30);

        Assert.Equal(1, badge.UnreadCount);
        Assert.True(overview.HasUnreadNotifications);
    }

    [Fact]
    public async Task RemoteControlViewModel_supports_multi_desktop_selection_per_device_cache_and_immediate_revoke_eviction()
    {
        var familyId = Guid.NewGuid();
        var pc1Id = Guid.NewGuid();
        var pc2Id = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 13, 11, 0, 0, TimeSpan.Zero);

        var kv = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(kv) { DesktopName = "PC Phòng học 1" };
        var cache = new ParentDataCache(kv, () => now);
        var state = new AppState
        {
            IsLinked = true,
            FamilyId = familyId,
            DesktopName = "PC Phòng học 1",
            TimeZone = "Asia/Ho_Chi_Minh",
        };
        var session = new SessionExpiryService(new MemoryTokenStore("efm_tok"), state, settings, cache);

        var admin = new StubFamilyAdminService(
        [
            new DeviceDto(pc1Id, "Desktop", "PC Phòng học 1", "windows", now.AddDays(-2), now.AddSeconds(-20), null),
            new DeviceDto(pc2Id, "Desktop", "PC Phòng học 2", "windows", now.AddDays(-1), now.AddSeconds(-40), null),
        ]);

        var data = new FakeParentDataService
        {
            ProtectionStateHandler = deviceId => Task.FromResult<ProtectionStateDto?>(
                deviceId == pc2Id
                    ? new ProtectionStateDto(pc2Id, "PC Phòng học 2", true, false, ProtectionStateSource.Manual, null, now, now, now, now)
                    : new ProtectionStateDto(pc1Id, "PC Phòng học 1", true, true, ProtectionStateSource.Schedule, null, now, now, now, now)),
        };

        var vm = new RemoteControlViewModel(
            data,
            cache,
            state,
            session,
            () => now,
            familyAdmin: admin,
            settings: settings);

        await vm.LoadAsync();
        Assert.True(vm.HasMultipleDesktops);
        Assert.Equal(2, vm.AvailableDesktops.Count);
        Assert.Equal(pc1Id, vm.TargetDesktopDeviceId);
        Assert.Equal("PC Phòng học 1", vm.DesktopDisplayName);
        Assert.True(vm.IsProtectionEnabled);

        // Select PC #2 from the desktop picker:
        await vm.SelectDesktopCommand.ExecuteAsync(pc2Id);
        Assert.Equal(pc2Id, vm.TargetDesktopDeviceId);
        Assert.Equal("PC Phòng học 2", vm.DesktopDisplayName);
        Assert.False(vm.IsProtectionEnabled);
        Assert.Equal("PC Phòng học 2", state.DesktopName);

        // Verify per-device cache stores both PCs independently:
        Assert.True(cache.TryGetProtectionState(pc1Id, out var cached1, out _));
        Assert.True(cached1!.Enabled);
        Assert.True(cache.TryGetProtectionState(pc2Id, out var cached2, out _));
        Assert.False(cached2!.Enabled);

        // Revoke PC #2 -> immediately evicted from cache & picker, falls back to PC #1:
        admin.Devices =
        [
            new DeviceDto(pc1Id, "Desktop", "PC Phòng học 1", "windows", now.AddDays(-2), now.AddSeconds(-10), null),
            new DeviceDto(pc2Id, "Desktop", "PC Phòng học 2", "windows", now.AddDays(-1), now.AddSeconds(-40), now),
        ];
        vm.HandleDeviceRevoked(pc2Id, admin.Devices);
        await Task.Delay(30);

        Assert.False(cache.TryGetProtectionState(pc2Id, out _, out _));
        Assert.False(vm.HasMultipleDesktops);
        Assert.Single(vm.AvailableDesktops);
        Assert.Equal(pc1Id, vm.TargetDesktopDeviceId);
        Assert.Equal("PC Phòng học 1", state.DesktopName);
        Assert.Equal("PC Phòng học 1", settings.DesktopName);
    }

    [Fact]
    public async Task NotificationBadgeService_dispatches_mutations_to_UI_thread_and_DeleteFamily_suppresses_spurious_401_expiry()
    {
        var now = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 12, 13);
        var kv = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(kv);
        var cache = new ParentDataCache(kv, () => now);
        var state = new AppState { IsLinked = true, FamilyId = Guid.NewGuid(), TimeZone = "Asia/Ho_Chi_Minh" };
        var session = new SessionExpiryService(new MemoryTokenStore("efm_tok"), state, settings, cache);
        var pushHub = new PushEventHub();
        var data = new FakeParentDataService();
        data.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification(NotificationKind.SecurityAlert, createdAt: now.AddSeconds(5))],
            null));

        var uiDispatchCount = 0;
        var propertyChangedOnUiDispatcher = 0;
        var insideUiDispatcher = new AsyncLocal<bool>();

        using var badge = new NotificationBadgeService(
            data,
            cache,
            state,
            settings,
            pushHub,
            uiDispatcher: action =>
            {
                Interlocked.Increment(ref uiDispatchCount);
                insideUiDispatcher.Value = true;
                try
                {
                    action();
                }
                finally
                {
                    insideUiDispatcher.Value = false;
                }
            });

        badge.PropertyChanged += (_, _) =>
        {
            if (insideUiDispatcher.Value)
                Interlocked.Increment(ref propertyChangedOnUiDispatcher);
        };

        await Task.Run(() =>
            pushHub.Publish(new PushNotificationPayload(
                PushNotificationType.SecurityAlert,
                "security_alert",
                today,
                "dedupe-sec-1",
                Guid.NewGuid().ToString("D"),
                null)));
        await Task.Delay(40);

        Assert.Equal(1, badge.UnreadCount);
        Assert.True(uiDispatchCount >= 1);
        Assert.True(propertyChangedOnUiDispatcher >= 1);

        // FamilyAdminService.DeleteFamilyAsync suppresses concurrent 401 SessionExpiryService.Expired alert:
        var expiredAlerts = 0;
        session.Expired += () => Interlocked.Increment(ref expiredAlerts);

        var deleteApi = new Concurrent401OnDeleteApiClient(session);
        var familyAdmin = new FamilyAdminService(deleteApi, session);
        await familyAdmin.DeleteFamilyAsync("XÓA");

        Assert.False(state.IsLinked);
        Assert.Equal(0, expiredAlerts);
    }

    [Fact]
    public async Task ReportsViewModel_resets_selected_date_on_family_switch_and_RemoteControlViewModel_isolates_revoked_desktop_command()
    {
        var familyA = Guid.NewGuid();
        var familyB = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 12, 13);
        var olderDay = today.AddDays(-2);

        var kv = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(kv);
        var cache = new ParentDataCache(kv, () => now);
        var state = new AppState { IsLinked = true, FamilyId = familyA, TimeZone = "Asia/Ho_Chi_Minh" };
        var session = new SessionExpiryService(new MemoryTokenStore("efm_tok"), state, settings, cache);
        var data = new FakeParentDataService();
        data.DailyHandler = (_, _, _) => Task.FromResult<IReadOnlyList<DailySummaryDto>>(
            state.FamilyId == familyA
                ? [TestSummaries.Daily(olderDay, studySeconds: 1800), TestSummaries.Daily(today, studySeconds: 600)]
                : [TestSummaries.Daily(olderDay, studySeconds: 120), TestSummaries.Daily(today, studySeconds: 3600)]);

        var reports = new ReportsViewModel(data, cache, state, session, () => now);
        await reports.LoadAsync(focusDate: olderDay);
        Assert.Contains(VietnameseFormat.DateShort(olderDay), reports.SelectedDateText);

        // Switch to Family B and call RefreshCommand -> MUST default to Family B's today instead of retaining Family A's olderDay!
        state.FamilyId = familyB;
        await reports.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(VietnameseFormat.Duration(3600), reports.SelectedStudyText);

        // Concurrent ParentDataCache operations remain thread-safe:
        await Parallel.ForEachAsync(Enumerable.Range(0, 16), (i, ct) =>
        {
            cache.MergeDaily([TestSummaries.Daily(today.AddDays(-(i % 7)), studySeconds: 300 + i)]);
            _ = cache.TryGetDaily(out _, out _);
            return ValueTask.CompletedTask;
        });

        // RemoteControlViewModel: late command completion for revoked PC #2 NEVER overwrites selected PC #1!
        var pc1Id = Guid.NewGuid();
        var pc2Id = Guid.NewGuid();
        var pollGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pollEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var admin = new StubFamilyAdminService(
        [
            new DeviceDto(pc1Id, "Desktop", "PC 1", "windows", now.AddDays(-1), now, null),
            new DeviceDto(pc2Id, "Desktop", "PC 2", "windows", now.AddDays(-1), now, null),
        ]);

        data.ProtectionStateHandler = id => Task.FromResult<ProtectionStateDto?>(
            id == pc2Id
                ? new ProtectionStateDto(pc2Id, "PC 2", true, false, ProtectionStateSource.Manual, null, now, now, now, now)
                : new ProtectionStateDto(pc1Id, "PC 1", true, true, ProtectionStateSource.Schedule, null, now, now, now, now));
        data.CreateCommandHandler = req => Task.FromResult(new EduFocus.Cloud.Contracts.Commands.CommandDto(
            Guid.NewGuid(),
            req.TargetDeviceId,
            Guid.NewGuid(),
            req.Kind,
            EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus.Pending,
            now,
            now.AddMinutes(1)));
        data.GetCommandHandler = id => Task.FromResult(new EduFocus.Cloud.Contracts.Commands.CommandDto(
            id,
            pc2Id,
            Guid.NewGuid(),
            EduFocus.Cloud.Contracts.Commands.RemoteCommandKind.EnableProtection,
            EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus.Succeeded,
            now,
            now.AddMinutes(1),
            CompletedAtUtc: now));

        var remoteVm = new RemoteControlViewModel(
            data,
            cache,
            state,
            session,
            () => now,
            delay: async (_, ct) =>
            {
                pollEntered.TrySetResult(true);
                await pollGate.Task.WaitAsync(ct);
            },
            familyAdmin: admin,
            settings: settings);

        await remoteVm.LoadAsync();
        await remoteVm.SelectDesktopCommand.ExecuteAsync(pc2Id);
        Assert.Equal(pc2Id, remoteVm.TargetDesktopDeviceId);
        Assert.False(remoteVm.IsProtectionEnabled);

        var enablePc2Task = remoteVm.ToggleProtectionCommand.ExecuteAsync(null);
        await pollEntered.Task;

        // While PC #2 command is polling, PC #2 is revoked -> UI switches back to PC #1 (Protection ON, Schedule):
        admin.Devices =
        [
            new DeviceDto(pc1Id, "Desktop", "PC 1", "windows", now.AddDays(-1), now, null),
            new DeviceDto(pc2Id, "Desktop", "PC 2", "windows", now.AddDays(-1), now, now),
        ];
        remoteVm.HandleDeviceRevoked(pc2Id, admin.Devices);
        await Task.Delay(25);
        Assert.Equal(pc1Id, remoteVm.TargetDesktopDeviceId);

        // Release PC #2's late poll -> MUST NOT write PC #2's success banner or overwrite TargetDesktopDeviceId!
        pollGate.TrySetResult(true);
        await enablePc2Task;

        Assert.Equal(pc1Id, remoteVm.TargetDesktopDeviceId);
        Assert.Empty(remoteVm.CommandSuccessMessage);
    }

    private sealed class ThrowingClaimApiClient(Exception error) : ICloudApiClient
    {
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, Uri cloudBaseUrl, bool authenticated = false, CancellationToken cancellationToken = default) =>
            Task.FromException<TResponse>(error);

        public Task<TResponse> GetAsync<TResponse>(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task PostAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PutAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, Uri cloudBaseUrl, string bearerToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class ControlledBillingService(Func<Task<FamilySubscriptionStatusDto>> fetch) : IBillingService
    {
        public Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubscriptionPlanDto>>([]);

        public Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(CancellationToken cancellationToken = default) =>
            fetch();

        public Task<CheckoutSessionDto> CreateCheckoutAsync(string planCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(long orderCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(string voucherCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubFamilyAdminService(IReadOnlyList<DeviceDto> initialDevices) : IFamilyAdminService
    {
        public IReadOnlyList<DeviceDto> Devices { get; set; } = initialDevices;

        public Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Devices);

        public Task RevokeDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task DeleteFamilyAsync(string confirmation, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class Concurrent401OnDeleteApiClient(SessionExpiryService session) : ICloudApiClient
    {
        public async Task DeleteAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default)
        {
            // Simulate a background poll receiving HTTP 401 right as DELETE /v1/family completes on the server:
            await session.HandleUnauthorizedAsync(cancellationToken);
        }

        public Task<TResponse> GetAsync<TResponse>(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, Uri cloudBaseUrl, bool authenticated = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task PostAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PutAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, Uri cloudBaseUrl, string bearerToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
