using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class SubscriptionPaywallViewModelTests
{
    [Fact]
    public async Task Personal_mode_generates_vietqr_session_and_auto_unlocks_on_wss_subscription_updated_push()
    {
        var harness = new ScreenHarness();
        var pushHub = new PushEventHub();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Hết hạn dùng thử",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                entitlements: [])
        };
        using var store = new SubscriptionStateStore(billing, harness.State, pushHub);
        var pairing = new FakePairingService();
        var admin = new FakeFamilyAdminService();

        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            pairing,
            admin,
            harness.State,
            harness.Session);

        var unlockedEvents = 0;
        vm.Unlocked += (_, _) => unlockedEvents++;

        await vm.LoadAsync();

        Assert.True(vm.IsPaywallLocked);
        Assert.False(vm.IsUnlocked);
        Assert.True(store.IsPaywallRequired);
        Assert.Equal(2, vm.PersonalPlans.Count);
        Assert.Equal(SubscriptionPlanCodes.B2CFamilyYearly, vm.SelectedPlan?.Code);

        await vm.CreateVietQrCheckoutAsync();

        Assert.True(vm.HasActiveCheckout);
        Assert.Contains("000201", vm.QrPayload);
        Assert.Contains("399.000", vm.CheckoutAmountText);
        Assert.Contains("EDUFOCUS", vm.CheckoutTransferContentText);

        // Simulate PayOS HMAC webhook completing on server and pushing subscription_updated over WSS!
        billing.Status = CreateStatus(
            harness.State.FamilyId!.Value,
            SubscriptionPlanCodes.B2CFamilyYearly,
            "Gói Gia đình Cá nhân (Theo năm)",
            SubscriptionStatusCode.Active,
            SubscriptionSourceCode.VietQrPayOs,
            entitlements: EntitlementCodes.AllPro);

        var parsed = PushNotificationPayloadParser.TryParse(
            new Dictionary<string, string>
            {
                ["type"] = "subscription_updated",
                ["notificationId"] = Guid.NewGuid().ToString("D")
            },
            out var pushPayload);
        Assert.True(parsed);
        pushHub.Publish(pushPayload!);

        // Wait briefly for the async silent store refresh to propagate
        for (var i = 0; i < 20 && !vm.IsUnlocked; i++)
            await Task.Delay(15);

        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsPaywallLocked);
        Assert.False(store.IsPaywallRequired);
        Assert.True(store.HasEntitlement(EntitlementCodes.LiveSnapshot));
        Assert.Equal(1, unlockedEvents);
    }

    [Fact]
    public async Task School_mode_enforces_privacy_acknowledgement_normalizes_voucher_and_maps_vietnamese_errors()
    {
        var harness = new ScreenHarness();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Hết hạn",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                entitlements: [])
        };
        using var store = new SubscriptionStateStore(billing, harness.State);
        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            new FakePairingService(),
            new FakeFamilyAdminService(),
            harness.State,
            harness.Session);

        await vm.LoadAsync();
        vm.SelectSchoolMode();

        Assert.True(vm.IsSchoolMode);
        vm.VoucherCodeInput = "edu sch 8f3k 92ma";

        // Cannot redeem before acknowledging the School-Family Privacy Boundary
        Assert.False(vm.CanRedeemVoucher);
        await vm.RedeemSchoolVoucherAsync();
        Assert.True(vm.StatusIsError);
        Assert.Contains("Quyền riêng tư", vm.StatusMessage);

        vm.SchoolPrivacyAcknowledged = true;
        Assert.True(vm.CanRedeemVoucher);

        // Simulate school_seats_exhausted error from Cloud API
        billing.VoucherFailure = new CloudApiException(409, "school_seats_exhausted", "Seats exhausted");
        await vm.RedeemSchoolVoucherAsync();
        Assert.Equal("EDU-SCH-8F3K-92MA", vm.VoucherCodeInput);
        Assert.True(vm.StatusIsError);
        Assert.Contains("hết tổng số suất bản quyền", vm.StatusMessage);

        // Simulate voucher_expired error
        billing.VoucherFailure = new CloudApiException(410, "voucher_expired", "Expired");
        await vm.RedeemSchoolVoucherAsync();
        Assert.Contains("đã hết hạn sử dụng", vm.StatusMessage);

        // Simulate school_suspended error from Cloud API
        billing.VoucherFailure = new CloudApiException(403, "school_suspended", "Suspended");
        await vm.RedeemSchoolVoucherAsync();
        Assert.Contains("hết hạn hoặc tạm ngưng", vm.StatusMessage);

        // Simulate successful school voucher redemption
        billing.VoucherFailure = null;
        billing.RedeemResult = new RedeemVoucherResponse(
            Redeemed: true,
            SchoolName: "Trường THPT Chuyên Thái Nguyên",
            ClassLabel: "11B5",
            ExpiresAtUtc: ScreenHarness.Now.AddDays(270),
            Subscription: CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.B2BSchoolStandard,
                "Gói Tập thể Nhà trường",
                SubscriptionStatusCode.Active,
                SubscriptionSourceCode.SchoolVoucher,
                entitlements: EntitlementCodes.AllPro,
                schoolName: "Trường THPT Chuyên Thái Nguyên",
                classLabel: "11B5"));

        await vm.RedeemSchoolVoucherAsync();

        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsPaywallLocked);
        Assert.Equal("Trường THPT Chuyên Thái Nguyên", vm.ActivatedSchoolName);
        Assert.Equal("11B5", vm.ActivatedClassLabel);
        Assert.Contains("Trường THPT Chuyên Thái Nguyên", vm.CurrentPlanSummaryText);
        Assert.Contains("11B5", vm.CurrentPlanSummaryText);
    }

    [Fact]
    public async Task Locked_paywall_always_allows_unlinking_and_deleting_family_data_with_XOA_without_paying()
    {
        var harness = new ScreenHarness();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Hết hạn",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                entitlements: [])
        };
        using var store = new SubscriptionStateStore(billing, harness.State);
        var pairing = new FakePairingService();
        var admin = new FakeFamilyAdminService();

        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            pairing,
            admin,
            harness.State,
            harness.Session);

        await vm.LoadAsync();
        Assert.True(vm.IsPaywallLocked);

        // Wrong confirmation word rejected
        Assert.False(await vm.DeleteFamilyCloudDataWithoutPayingAsync("xoa"));
        Assert.Equal(0, admin.DeleteCalls);

        // Exact "XÓA" deletes family data even while locked on paywall (INV-PRIV-01)
        Assert.True(await vm.DeleteFamilyCloudDataWithoutPayingAsync("XÓA"));
        Assert.Equal(1, admin.DeleteCalls);

        // Unlink also succeeds without paying
        var unlinkOutcome = await vm.UnlinkWithoutPayingAsync();
        Assert.Equal(UnlinkOutcome.Revoked, unlinkOutcome);
        Assert.Equal(1, pairing.UnlinkCalls);
    }

    [Fact]
    public async Task LoadAsync_from_unloaded_null_store_when_already_Trialing_never_fires_premature_Unlocked_event()
    {
        var harness = new ScreenHarness();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                "trial_14d",
                "Dùng thử 14 ngày",
                SubscriptionStatusCode.Trialing,
                SubscriptionSourceCode.Trial,
                entitlements: EntitlementCodes.AllPro),
        };
        using var store = new SubscriptionStateStore(billing, harness.State);
        Assert.Null(store.CurrentStatus);

        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            new FakePairingService(),
            new FakeFamilyAdminService(),
            harness.State,
            harness.Session);

        var unlockedCount = 0;
        vm.Unlocked += (_, _) => unlockedCount++;

        await vm.LoadAsync();

        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsPaywallLocked);
        Assert.Equal(0, unlockedCount);
    }

    [Fact]
    public async Task Selecting_different_personal_plan_updates_IsSelected_highlight_and_clears_stale_VietQR_checkout()
    {
        var harness = new ScreenHarness();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Hết hạn",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                entitlements: [])
        };
        using var store = new SubscriptionStateStore(billing, harness.State);
        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            new FakePairingService(),
            new FakeFamilyAdminService(),
            harness.State,
            harness.Session);

        await vm.LoadAsync();

        var yearly = Assert.Single(vm.PersonalPlans, p => p.Code == SubscriptionPlanCodes.B2CFamilyYearly);
        var monthly = Assert.Single(vm.PersonalPlans, p => p.Code == SubscriptionPlanCodes.B2CFamilyMonthly);
        Assert.True(yearly.IsSelected);
        Assert.False(monthly.IsSelected);
        Assert.Contains("Đang chọn", yearly.EffectiveBadgeText);

        // Generate Yearly VietQR (399.000 ₫):
        await vm.CreateVietQrCheckoutAsync();
        Assert.True(vm.HasActiveCheckout);
        Assert.Contains("399.000", vm.CheckoutAmountText);

        // Switch selection to Monthly (49.000 ₫) -> MUST immediately update IsSelected AND clear stale Yearly VietQR!
        vm.SelectPlan(monthly);
        Assert.False(yearly.IsSelected);
        Assert.True(monthly.IsSelected);
        Assert.True(monthly.HasBadge);
        Assert.Equal("Đang chọn", monthly.EffectiveBadgeText);
        Assert.False(vm.HasActiveCheckout);
        Assert.Null(vm.ActiveCheckout);
        Assert.Empty(vm.QrPayload);
        Assert.Empty(vm.CheckoutAmountText);
    }

    [Fact]
    public async Task Background_WSS_push_marshals_all_property_mutations_through_uiDispatcher_and_foreground_polling_auto_unlocks_without_WSS()
    {
        var harness = new ScreenHarness();
        var pushHub = new PushEventHub();
        var billing = new FakeBillingService
        {
            Status = CreateStatus(
                harness.State.FamilyId!.Value,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Hết hạn dùng thử",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                entitlements: []),
        };
        using var store = new SubscriptionStateStore(billing, harness.State, pushHub);

        var dispatchedCount = 0;
        var pollGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var vm = new SubscriptionPaywallViewModel(
            billing,
            store,
            new FakePairingService(),
            new FakeFamilyAdminService(),
            harness.State,
            harness.Session,
            uiDispatcher: action =>
            {
                Interlocked.Increment(ref dispatchedCount);
                action();
            },
            delay: (_, ct) => pollGate.Task.WaitAsync(ct));

        var unlockedEvents = 0;
        vm.Unlocked += (_, _) => unlockedEvents++;

        vm.SetViewForegroundState(true);
        await vm.LoadAsync();
        Assert.True(vm.IsPaywallLocked);

        await vm.CreateVietQrCheckoutAsync();
        Assert.True(vm.HasActiveCheckout);

        // 1. User pays in banking app while WSS is disconnected -> foreground checkout poll auto-unlocks!
        billing.Status = CreateStatus(
            harness.State.FamilyId!.Value,
            SubscriptionPlanCodes.B2CFamilyMonthly,
            "Gói Tháng",
            SubscriptionStatusCode.Active,
            SubscriptionSourceCode.VietQrPayOs,
            entitlements: EntitlementCodes.AllPro);
        pollGate.TrySetResult();

        for (var i = 0; i < 30 && !vm.IsUnlocked; i++)
            await Task.Delay(15);

        Assert.True(vm.IsUnlocked);
        Assert.False(vm.HasActiveCheckout);
        Assert.Equal(1, unlockedEvents);
        Assert.True(Volatile.Read(ref dispatchedCount) >= 1);

        // 2. Background thread WSS push also routes through uiDispatcher
        var beforePushDispatches = Volatile.Read(ref dispatchedCount);
        await Task.Run(() =>
        {
            var ok = PushNotificationPayloadParser.TryParse(
                new Dictionary<string, string>
                {
                    ["type"] = "subscription_updated",
                    ["notificationId"] = Guid.NewGuid().ToString("D"),
                },
                out var payload);
            Assert.True(ok);
            pushHub.Publish(payload!);
        });

        for (var i = 0; i < 20 && Volatile.Read(ref dispatchedCount) == beforePushDispatches; i++)
            await Task.Delay(15);

        Assert.True(Volatile.Read(ref dispatchedCount) > beforePushDispatches);
    }

    private static FamilySubscriptionStatusDto CreateStatus(
        Guid familyId,
        string planCode,
        string displayNameVi,
        SubscriptionStatusCode status,
        SubscriptionSourceCode source,
        IReadOnlyList<string> entitlements,
        string? schoolName = null,
        string? classLabel = null) =>
        new(
            familyId,
            planCode,
            displayNameVi,
            status,
            source,
            ScreenHarness.Now,
            ScreenHarness.Now.AddDays(365),
            ScreenHarness.Now.AddDays(368),
            schoolName,
            classLabel,
            entitlements,
            MaxDesktopDevices: 3,
            MaxMobileDevices: 3,
            EvaluatedAtUtc: ScreenHarness.Now);

    private sealed class FakeBillingService : IBillingService
    {
        public FamilySubscriptionStatusDto Status { get; set; } = null!;
        public Exception? VoucherFailure { get; set; }
        public RedeemVoucherResponse? RedeemResult { get; set; }

        public Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubscriptionPlanDto>>(
            [
                new SubscriptionPlanDto(
                    SubscriptionPlanCodes.B2CFamilyMonthly,
                    "Gói Gia đình Cá nhân (Theo tháng)",
                    "Family Monthly",
                    "monthly",
                    49_000,
                    "VND",
                    3,
                    3,
                    EntitlementCodes.AllPro,
                    IsInstitutional: false),
                new SubscriptionPlanDto(
                    SubscriptionPlanCodes.B2CFamilyYearly,
                    "Gói Gia đình Cá nhân (Theo năm)",
                    "Family Yearly",
                    "yearly",
                    399_000,
                    "VND",
                    3,
                    3,
                    EntitlementCodes.AllPro,
                    IsInstitutional: false),
                new SubscriptionPlanDto(
                    SubscriptionPlanCodes.B2BSchoolStandard,
                    "Gói Tập thể Nhà trường",
                    "School Standard",
                    "academic_year",
                    0,
                    "VND",
                    2,
                    2,
                    EntitlementCodes.AllPro,
                    IsInstitutional: true)
            ]);

        public Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Status);

        public Task<CheckoutSessionDto> CreateCheckoutAsync(string planCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CheckoutSessionDto(
                Guid.NewGuid(),
                OrderCode: 2612120001,
                PlanCode: planCode,
                AmountVnd: planCode == SubscriptionPlanCodes.B2CFamilyYearly ? 399_000 : 49_000,
                Currency: "VND",
                QrPayload: "00020101021238570010A00000072701270006970422011301234567899990208QRIBFTTA530370454063990005802VN62180814EDUFOCUS2612126304ABCD",
                CheckoutUrl: "https://pay.payos.vn/web/demo",
                BankBin: "970422",
                AccountNumber: "0123456789999",
                AccountName: "CONG TY TNHH Q TECH",
                TransferContent: "EDUFOCUS 2612120001",
                ExpiresAtUtc: ScreenHarness.Now.AddMinutes(30),
                IsSandbox: true));

        public Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(long orderCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BillingActivationResultDto(true, false, Status));

        public Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(string voucherCode, CancellationToken cancellationToken = default)
        {
            if (VoucherFailure is not null)
                throw VoucherFailure;

            return Task.FromResult(RedeemResult!);
        }
    }

    private sealed class FakePairingService : IPairingService
    {
        public int UnlinkCalls { get; private set; }

        public Task<ClaimPairingResponse> ClaimAsync(
            PairingClaim claim,
            MobileDeviceIdentity identity,
            bool replaceExisting,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UnlinkAsync(CancellationToken cancellationToken = default)
        {
            UnlinkCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFamilyAdminService : IFamilyAdminService
    {
        public int DeleteCalls { get; private set; }

        public Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DeviceDto>>([]);

        public Task RevokeDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task DeleteFamilyAsync(string confirmation, CancellationToken cancellationToken = default)
        {
            DeleteCalls++;
            return Task.CompletedTask;
        }
    }
}
