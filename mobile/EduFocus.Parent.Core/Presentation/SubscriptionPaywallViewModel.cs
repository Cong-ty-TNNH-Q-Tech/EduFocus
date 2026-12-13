using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class PaywallPlanOption(
    string Code,
    string DisplayNameVi,
    string CycleLabel,
    string PriceText,
    string? SavingsBadge,
    bool IsRecommended,
    long PriceVnd) : ObservableObject
{
    public string Code { get; } = Code;

    public string DisplayNameVi { get; } = DisplayNameVi;

    public string CycleLabel { get; } = CycleLabel;

    public string PriceText { get; } = PriceText;

    public string? SavingsBadge { get; } = SavingsBadge;

    public bool IsRecommended { get; } = IsRecommended;

    public long PriceVnd { get; } = PriceVnd;

    [ObservableProperty] private bool _isSelected;

    public bool HasBadge => IsSelected || !string.IsNullOrWhiteSpace(SavingsBadge);

    public string EffectiveBadgeText => IsSelected
        ? string.IsNullOrWhiteSpace(SavingsBadge)
            ? "Đang chọn"
            : $"Đang chọn · {SavingsBadge}"
        : SavingsBadge ?? string.Empty;

    public string AccessibilityDescription => IsSelected
        ? $"{DisplayNameVi}, {PriceText}, đang được chọn"
        : $"{DisplayNameVi}, {PriceText}, chạm để chọn";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(HasBadge));
        OnPropertyChanged(nameof(EffectiveBadgeText));
        OnPropertyChanged(nameof(AccessibilityDescription));
    }
}

/// <summary>
/// Dual-mode subscription paywall and license activation ViewModel (ADR-25, Issue #190):
/// Mode 0 — Personal Family Plan (VietQR / PayOS / Sandbox instant checkout + WSS unlock).
/// Mode 1 — Institutional School Voucher (<c>EDU-SCH-XXXX-XXXX</c>) with mandatory
/// School-Family Privacy Boundary disclosure.
/// Always preserves GDPR / Decree 13/2023 data-rights escape hatches (Privacy Notice,
/// Unlink device, and Delete family cloud data <c>XÓA</c>) without requiring payment.
/// </summary>
public sealed partial class SubscriptionPaywallViewModel : ObservableObject, IDisposable
{
    public const string DeleteConfirmationWord = FamilyAdminService.DeleteConfirmation;

    public const string SchoolPrivacyWhatSchoolSeesText =
        "• Nhà trường CHỈ thấy: Trạng thái mã suất bản quyền đã được kích hoạt, nhãn lớp học gắn với mã (ví dụ 11B5) và thời hạn hợp đồng năm học.";

    public const string SchoolPrivacyWhatSchoolNeverSeesText =
        "• Nhà trường TUYỆT ĐỐI KHÔNG thấy: Ảnh chụp màn hình, ảnh webcam, danh sách trang web/ứng dụng con dùng ở nhà, thời điểm bật/tắt bảo vệ hay bất kỳ thông báo riêng nào của gia đình.";

    public static readonly TimeSpan DefaultCheckoutPollInterval = TimeSpan.FromSeconds(4);
    public const int MaxCheckoutPollAttempts = 240;

    private readonly IBillingService _billing;
    private readonly SubscriptionStateStore _store;
    private readonly IPairingService _pairing;
    private readonly IFamilyAdminService _admin;
    private readonly AppState _appState;
    private readonly SessionExpiryService _session;
    private readonly Action<Action>? _uiDispatcher;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    private SynchronizationContext? _uiSyncContext;
    private CancellationTokenSource? _checkoutPollCts;
    private bool? _hadKnownMobileAccess;
    private int _suppressAutoUnlockDepth;
    private bool _isViewForeground;
    private bool _disposed;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private int _selectedModeIndex;
    [ObservableProperty] private IReadOnlyList<PaywallPlanOption> _personalPlans = [];
    [ObservableProperty] private PaywallPlanOption? _selectedPlan;

    [ObservableProperty] private string _currentStatusBadge = "Chưa kích hoạt";
    [ObservableProperty] private string _currentPlanSummaryText = "Gói bản quyền gia đình hiện chưa kích hoạt hoặc đã hết hạn.";
    [ObservableProperty] private bool _isPaywallLocked;
    [ObservableProperty] private bool _isUnlocked;

    [ObservableProperty] private CheckoutSessionDto? _activeCheckout;
    [ObservableProperty] private string _qrPayload = string.Empty;
    [ObservableProperty] private string _checkoutAmountText = string.Empty;
    [ObservableProperty] private string _checkoutBankText = string.Empty;
    [ObservableProperty] private string _checkoutAccountNameText = string.Empty;
    [ObservableProperty] private string _checkoutTransferContentText = string.Empty;
    [ObservableProperty] private string _checkoutOrderCodeText = string.Empty;
    [ObservableProperty] private bool _isSandboxCheckout;

    [ObservableProperty] private string _voucherCodeInput = string.Empty;
    [ObservableProperty] private bool _schoolPrivacyAcknowledged;
    [ObservableProperty] private string _activatedSchoolName = string.Empty;
    [ObservableProperty] private string _activatedClassLabel = string.Empty;

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;

    public SubscriptionPaywallViewModel(
        IBillingService billing,
        SubscriptionStateStore store,
        IPairingService pairing,
        IFamilyAdminService admin,
        AppState appState,
        SessionExpiryService session,
        Action<Action>? uiDispatcher = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _billing = billing ?? throw new ArgumentNullException(nameof(billing));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
        _appState = appState ?? throw new ArgumentNullException(nameof(appState));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _uiDispatcher = uiDispatcher;
        _delay = delay ?? Task.Delay;
        _uiSyncContext = SynchronizationContext.Current;

        _store.Changed += OnSubscriptionStoreChanged;
        ApplySubscriptionStatus(_store.CurrentStatus, triggerUnlockEvent: false);
    }

    public event EventHandler? Unlocked;

    public bool IsNotBusy => !IsBusy;

    public bool IsPersonalMode => SelectedModeIndex == 0;

    public bool IsSchoolMode => SelectedModeIndex == 1;

    public bool HasActiveCheckout => ActiveCheckout is not null && !string.IsNullOrWhiteSpace(QrPayload);

    public bool HasStatusMessage => StatusMessage.Length > 0;

    public bool HasActivatedSchool => ActivatedSchoolName.Length > 0;

    public bool HasActivatedClass => ActivatedClassLabel.Length > 0;

    public bool CanCreateCheckout => !IsBusy && SelectedPlan is not null;

    public bool CanRedeemVoucher =>
        !IsBusy
        && SchoolPrivacyAcknowledged
        && NormalizeSchoolVoucherCode(VoucherCodeInput).Length >= 16;

    partial void OnIsBusyChanged(bool value) => NotifyDerivedState();

    partial void OnSelectedModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsPersonalMode));
        OnPropertyChanged(nameof(IsSchoolMode));
    }

    partial void OnPersonalPlansChanged(IReadOnlyList<PaywallPlanOption> value) =>
        SyncSelectedPlanHighlights(SelectedPlan);

    partial void OnSelectedPlanChanged(PaywallPlanOption? value)
    {
        SyncSelectedPlanHighlights(value);
        if (ActiveCheckout is not null
            && (value is null || !string.Equals(ActiveCheckout.PlanCode, value.Code, StringComparison.OrdinalIgnoreCase)))
        {
            ClearActiveCheckoutSession();
            if (value is not null)
            {
                SetStatus(
                    $"Đã chọn {value.DisplayNameVi}. Bấm “Tạo mã VietQR thanh toán” để tạo mã thanh toán mới.",
                    isError: false);
            }
        }

        OnPropertyChanged(nameof(CanCreateCheckout));
    }

    partial void OnActiveCheckoutChanged(CheckoutSessionDto? value)
    {
        OnPropertyChanged(nameof(HasActiveCheckout));
        UpdateCheckoutPollingLoop();
    }

    partial void OnQrPayloadChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveCheckout));
        UpdateCheckoutPollingLoop();
    }

    partial void OnVoucherCodeInputChanged(string value) =>
        OnPropertyChanged(nameof(CanRedeemVoucher));

    partial void OnSchoolPrivacyAcknowledgedChanged(bool value) =>
        OnPropertyChanged(nameof(CanRedeemVoucher));

    partial void OnStatusMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasStatusMessage));

    partial void OnActivatedSchoolNameChanged(string value) =>
        OnPropertyChanged(nameof(HasActivatedSchool));

    partial void OnActivatedClassLabelChanged(string value) =>
        OnPropertyChanged(nameof(HasActivatedClass));

    [RelayCommand]
    public void SelectPersonalMode()
    {
        SelectedModeIndex = 0;
        SetStatus(string.Empty, false);
    }

    [RelayCommand]
    public void SelectSchoolMode()
    {
        SelectedModeIndex = 1;
        SetStatus(string.Empty, false);
    }

    [RelayCommand]
    public void SelectPlan(PaywallPlanOption? option)
    {
        if (option is null)
            return;

        SelectedPlan = option;
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy)
            return;

        IsBusy = true;
        SetStatus(string.Empty, false);
        _suppressAutoUnlockDepth++;

        try
        {
            var plansTask = _billing.GetPlansAsync(cancellationToken);
            var statusTask = _appState.IsLinked
                ? _store.RefreshAsync(cancellationToken)
                : Task.FromResult<FamilySubscriptionStatusDto?>(null);

            await Task.WhenAll(plansTask, statusTask);

            IReadOnlyList<PaywallPlanOption> mappedPlans = (await plansTask)
                .Where(plan => !plan.IsInstitutional)
                .OrderByDescending(plan => plan.BillingCycle.Equals("yearly", StringComparison.OrdinalIgnoreCase))
                .Select(ToPlanOption)
                .ToList();

            if (mappedPlans.Count == 0)
                mappedPlans = BuildDefaultPersonalPlans();

            PersonalPlans = mappedPlans;
            SelectedPlan ??= mappedPlans.FirstOrDefault(p => p.IsRecommended) ?? mappedPlans[0];

            ApplySubscriptionStatus(await statusTask, triggerUnlockEvent: false);
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            if (PersonalPlans.Count == 0)
            {
                var fallback = BuildDefaultPersonalPlans();
                PersonalPlans = fallback;
                SelectedPlan ??= fallback[0];
            }

            SetStatus(CloudErrors.Describe(ex), isError: true);
        }
        finally
        {
            _suppressAutoUnlockDepth--;
            IsBusy = false;
            UpdateCheckoutPollingLoop();
        }
    }

    [RelayCommand]
    public async Task CreateVietQrCheckoutAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy || SelectedPlan is not { } plan)
            return;

        IsBusy = true;
        SetStatus("Đang khởi tạo mã VietQR thanh toán...", false);

        try
        {
            var session = await _billing.CreateCheckoutAsync(plan.Code, cancellationToken);
            ActiveCheckout = session;
            QrPayload = session.QrPayload;
            CheckoutAmountText = FormatVnd(session.AmountVnd);
            CheckoutBankText = $"BIN {session.BankBin} · STK: {session.AccountNumber}";
            CheckoutAccountNameText = session.AccountName;
            CheckoutTransferContentText = session.TransferContent;
            CheckoutOrderCodeText = session.OrderCode.ToString(CultureInfo.InvariantCulture);
            IsSandboxCheckout = session.IsSandbox;

            SetStatus(
                "Quét mã VietQR bằng ứng dụng Ngân hàng. Màn hình sẽ tự động mở khóa ngay khi giao dịch hoàn tất.",
                isError: false);
            UpdateCheckoutPollingLoop();
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            SetStatus(DescribeBillingError(ex), isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task CheckPaymentStatusAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy)
            return;

        IsBusy = true;
        SetStatus("Đang kiểm tra trạng thái gói bản quyền...", false);

        try
        {
            var status = await _store.RefreshAsync(cancellationToken);
            if (SubscriptionStateStore.HasMobileAccess(status))
            {
                SetStatus($"Đã kích hoạt thành công: {status!.PlanDisplayNameVi}!", isError: false);
            }
            else
            {
                SetStatus(
                    "Chưa ghi nhận thanh toán mới. Nếu bạn vừa chuyển khoản VietQR, vui lòng đợi vài giây rồi kiểm tra lại.",
                    isError: false);
            }
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            SetStatus(CloudErrors.Describe(ex), isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task CompleteSandboxPaymentAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy || ActiveCheckout is not { IsSandbox: true } checkout)
            return;

        IsBusy = true;
        SetStatus("Đang xác nhận giao dịch Sandbox Demo...", false);

        try
        {
            var result = await _billing
                .CompleteSandboxCheckoutAsync(checkout.OrderCode, cancellationToken);

            if (result.Subscription is not null)
                _store.Apply(result.Subscription);
            else
                await _store.RefreshAsync(cancellationToken);

            SetStatus("Đã kích hoạt Gói Gia đình thành công (Chế độ Demo)!", isError: false);
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            SetStatus(DescribeBillingError(ex), isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task RedeemSchoolVoucherAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy)
            return;

        if (!SchoolPrivacyAcknowledged)
        {
            SetStatus(
                "Vui lòng xác nhận đã đọc cam kết Ranh giới Quyền riêng tư Nhà trường – Gia đình trước khi kích hoạt mã.",
                isError: true);
            return;
        }

        var normalized = NormalizeSchoolVoucherCode(VoucherCodeInput);
        if (normalized.Length < 16)
        {
            SetStatus("Vui lòng nhập đầy đủ mã kích hoạt nhà trường theo định dạng EDU-SCH-XXXX-XXXX.", isError: true);
            return;
        }

        VoucherCodeInput = normalized;
        IsBusy = true;
        SetStatus("Đang xác thực mã suất bản quyền nhà trường...", false);

        try
        {
            var redeemed = await _billing
                .RedeemSchoolVoucherAsync(normalized, cancellationToken);

            ActivatedSchoolName = redeemed.SchoolName;
            ActivatedClassLabel = redeemed.ClassLabel ?? string.Empty;
            _store.Apply(redeemed.Subscription);

            var classSuffix = string.IsNullOrWhiteSpace(redeemed.ClassLabel)
                ? string.Empty
                : $" (Lớp {redeemed.ClassLabel})";
            SetStatus(
                $"Đã kích hoạt thành công Gói Tập thể {redeemed.SchoolName}{classSuffix}!",
                isError: false);
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            SetStatus(DescribeVoucherError(ex), isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// GDPR / Decree 13/2023 mandatory escape hatch (<c>INV-PRIV-01</c>):
    /// Parent can always unlink this phone without paying.
    /// </summary>
    public async Task<UnlinkOutcome?> UnlinkWithoutPayingAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy)
            return null;

        StopCheckoutPollingLoop();
        IsBusy = true;
        try
        {
            var outcome = await _pairing.UnlinkWithStatusAsync(cancellationToken);
            _store.Clear();
            return outcome;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// GDPR / Decree 13/2023 mandatory escape hatch (<c>INV-PRIV-01</c>):
    /// Parent can always permanently delete all family cloud data (<c>XÓA</c>) without paying.
    /// </summary>
    public async Task<bool> DeleteFamilyCloudDataWithoutPayingAsync(
        string confirmation,
        CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (IsBusy)
            return false;

        if (!string.Equals(confirmation?.Trim(), DeleteConfirmationWord, StringComparison.Ordinal))
        {
            SetStatus($"Bạn phải nhập đúng chữ “{DeleteConfirmationWord}” để xác nhận xóa dữ liệu cloud.", isError: true);
            return false;
        }

        StopCheckoutPollingLoop();
        IsBusy = true;
        try
        {
            await _admin.DeleteFamilyAsync(DeleteConfirmationWord, cancellationToken);
            _store.Clear();
            return true;
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await _session.HandleUnauthorizedAsync(ex, cancellationToken);

            SetStatus(CloudErrors.Describe(ex), isError: true);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SetViewForegroundState(bool isForeground)
    {
        if (_disposed)
            return;

        _isViewForeground = isForeground;
        if (isForeground)
            CaptureUiContextIfAvailable();

        UpdateCheckoutPollingLoop();
    }

    public async Task OnAppResumedAsync(CancellationToken cancellationToken = default)
    {
        CaptureUiContextIfAvailable();
        if (_disposed || !_appState.IsLinked || IsBusy)
            return;

        if (!IsUnlocked || HasActiveCheckout)
        {
            try
            {
                await _store.RefreshAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                if (CloudErrors.IsUnauthorized(ex))
                    await _session.HandleUnauthorizedAsync(ex, cancellationToken);
            }
        }

        UpdateCheckoutPollingLoop();
    }

    public static string NormalizeSchoolVoucherCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var alnum = new StringBuilder(16);
        foreach (var ch in raw.Trim().ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(ch))
                alnum.Append(ch);
        }

        var compact = alnum.ToString();
        if (compact.Length == 8)
            compact = "EDUSCH" + compact;

        if (compact.StartsWith("EDUSCH", StringComparison.Ordinal) && compact.Length == 14)
        {
            return $"EDU-SCH-{compact.Substring(6, 4)}-{compact.Substring(10, 4)}";
        }

        return raw.Trim().ToUpperInvariant();
    }

    public static string FormatVnd(long amountVnd) =>
        string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} ₫", amountVnd);

    public static string DescribeVoucherError(Exception exception)
    {
        if (exception is CloudApiException api)
        {
            return api.Code switch
            {
                "invalid_voucher" =>
                    "Mã kích hoạt nhà trường không đúng hoặc không tồn tại. Vui lòng kiểm tra lại mã EDU-SCH-XXXX-XXXX.",
                "voucher_expired" =>
                    "Mã kích hoạt nhà trường này đã hết hạn sử dụng. Vui lòng liên hệ giáo viên chủ nhiệm hoặc nhà trường.",
                "voucher_exhausted" =>
                    "Mã kích hoạt này đã sử dụng hết số lượt cho phép.",
                "school_seats_exhausted" =>
                    "Nhà trường đã sử dụng hết tổng số suất bản quyền đã đăng ký. Vui lòng liên hệ ban quản trị nhà trường.",
                "school_suspended" or "school_inactive" or "school_contract_expired" =>
                    "Hợp đồng gói tập thể của nhà trường hiện đã hết hạn hoặc tạm ngưng.",
                "voucher_already_redeemed" =>
                    "Gia đình bạn đã kích hoạt mã nhà trường này trước đó rồi.",
                "voucher_rate_limited" =>
                    "Bạn đã thử nhập sai mã quá 5 lần. Vui lòng đợi 15 phút rồi thử lại.",
                _ when api.StatusCode == 429 =>
                    "Bạn đã thử nhập mã quá nhiều lần. Vui lòng đợi 15 phút rồi thử lại.",
                _ => CloudErrors.Describe(exception)
            };
        }

        return CloudErrors.Describe(exception);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _isViewForeground = false;
        StopCheckoutPollingLoop();
        _store.Changed -= OnSubscriptionStoreChanged;
    }

    private void OnSubscriptionStoreChanged(FamilySubscriptionStatusDto? status) =>
        InvokeOnUi(() => ApplySubscriptionStatus(status, triggerUnlockEvent: _suppressAutoUnlockDepth == 0));

    private void ApplySubscriptionStatus(FamilySubscriptionStatusDto? status, bool triggerUnlockEvent)
    {
        if (status is null)
        {
            _hadKnownMobileAccess = null;
            IsPaywallLocked = false;
            IsUnlocked = false;
            ActiveCheckout = null;
            QrPayload = string.Empty;
            ActivatedSchoolName = string.Empty;
            ActivatedClassLabel = string.Empty;
            CurrentStatusBadge = "Chưa tải trạng thái";
            CurrentPlanSummaryText = "Kiểm tra kết nối mạng để đồng bộ trạng thái gói bản quyền gia đình.";
            StopCheckoutPollingLoop();
            return;
        }

        var hasAccess = SubscriptionStateStore.HasMobileAccess(status);
        var wasKnownLocked = _hadKnownMobileAccess == false;
        _hadKnownMobileAccess = hasAccess;

        IsPaywallLocked = !hasAccess;
        IsUnlocked = hasAccess;

        CurrentStatusBadge = status.Status switch
        {
            SubscriptionStatusCode.Trialing => "Đang dùng thử",
            SubscriptionStatusCode.Active => "Đang hoạt động",
            SubscriptionStatusCode.GracePeriod => "Thời gian ân hạn",
            _ => "Cần kích hoạt gói"
        };

        if (!string.IsNullOrWhiteSpace(status.SchoolOrganizationName))
        {
            ActivatedSchoolName = status.SchoolOrganizationName!;
            ActivatedClassLabel = status.ClassLabel ?? string.Empty;
        }
        else
        {
            ActivatedSchoolName = string.Empty;
            ActivatedClassLabel = string.Empty;
        }

        var zone = FamilyCalendar.Resolve(_appState.TimeZone);
        var expiryText = status.CurrentPeriodEndUtc is { } endUtc
            ? TimeZoneInfo.ConvertTime(endUtc, zone).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : "—";

        CurrentPlanSummaryText = hasAccess
            ? !string.IsNullOrWhiteSpace(status.SchoolOrganizationName)
                ? $"{status.PlanDisplayNameVi} · {status.SchoolOrganizationName}"
                  + (string.IsNullOrWhiteSpace(status.ClassLabel) ? string.Empty : $" (Lớp {status.ClassLabel})")
                  + $" · Hiệu lực đến {expiryText}."
                : $"{status.PlanDisplayNameVi} · Hiệu lực đến {expiryText}."
            : "Thời gian dùng thử hoặc gói thuê bao đã kết thúc. Chọn Gói Cá nhân Gia đình hoặc nhập Mã Tập thể Nhà trường để tiếp tục sử dụng ứng dụng di động (Chặn Web/Lịch học cơ bản trên máy tính vẫn hoạt động miễn phí).";

        if (hasAccess)
        {
            StopCheckoutPollingLoop();
        }

        if (hasAccess && triggerUnlockEvent && wasKnownLocked)
        {
            ActiveCheckout = null;
            QrPayload = string.Empty;
            SetStatus($"Đã mở khóa bản quyền thành công: {status.PlanDisplayNameVi}!", isError: false);
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    private void CaptureUiContextIfAvailable()
    {
        if (_uiSyncContext is null && SynchronizationContext.Current is { } current)
        {
            _uiSyncContext = current;
        }
    }

    private void InvokeOnUi(Action action)
    {
        if (_uiDispatcher is not null)
        {
            _uiDispatcher(action);
            return;
        }

        if (_uiSyncContext is { } ctx && !ReferenceEquals(SynchronizationContext.Current, ctx))
        {
            ctx.Post(static s => ((Action)s!)(), action);
            return;
        }

        action();
    }

    private void UpdateCheckoutPollingLoop()
    {
        var shouldPoll = !_disposed
            && _isViewForeground
            && _appState.IsLinked
            && HasActiveCheckout
            && !IsUnlocked;

        if (!shouldPoll)
        {
            StopCheckoutPollingLoop();
            return;
        }

        if (_checkoutPollCts is not null)
            return;

        var cts = new CancellationTokenSource();
        _checkoutPollCts = cts;
        _ = RunCheckoutPollingLoopAsync(cts);
    }

    private void StopCheckoutPollingLoop()
    {
        var existing = Interlocked.Exchange(ref _checkoutPollCts, null);
        if (existing is null)
            return;

        try
        {
            existing.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            existing.Dispose();
        }
    }

    private async Task RunCheckoutPollingLoopAsync(CancellationTokenSource cts)
    {
        var token = cts.Token;
        var attempts = 0;
        try
        {
            while (!token.IsCancellationRequested
                && !_disposed
                && _isViewForeground
                && _appState.IsLinked
                && HasActiveCheckout
                && !IsUnlocked
                && attempts < MaxCheckoutPollAttempts)
            {
                attempts++;
                await _delay(DefaultCheckoutPollInterval, token);
                if (token.IsCancellationRequested || !_isViewForeground || !HasActiveCheckout || IsUnlocked)
                    break;

                try
                {
                    await _store.RefreshAsync(token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (CloudErrors.IsUnauthorized(ex))
                    {
                        await _session.HandleUnauthorizedAsync(ex, CancellationToken.None);
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_checkoutPollCts, cts))
            {
                _checkoutPollCts = null;
                cts.Dispose();
            }
        }
    }

    private static PaywallPlanOption ToPlanOption(SubscriptionPlanDto plan)
    {
        var isYearly = plan.BillingCycle.Equals("yearly", StringComparison.OrdinalIgnoreCase);
        return new PaywallPlanOption(
            plan.Code,
            plan.DisplayNameVi,
            isYearly ? "Thanh toán theo năm (365 ngày)" : "Thanh toán theo tháng (30 ngày)",
            isYearly ? $"{FormatVnd(plan.PriceVnd)} / năm" : $"{FormatVnd(plan.PriceVnd)} / tháng",
            isYearly ? "Tiết kiệm 32%" : null,
            IsRecommended: isYearly,
            plan.PriceVnd);
    }

    private static IReadOnlyList<PaywallPlanOption> BuildDefaultPersonalPlans() =>
    [
        new PaywallPlanOption(
            SubscriptionPlanCodes.B2CFamilyYearly,
            "Gói Gia đình Cá nhân (Theo năm)",
            "Thanh toán theo năm (365 ngày)",
            "399.000 ₫ / năm",
            "Tiết kiệm 32%",
            IsRecommended: true,
            399_000),
        new PaywallPlanOption(
            SubscriptionPlanCodes.B2CFamilyMonthly,
            "Gói Gia đình Cá nhân (Theo tháng)",
            "Thanh toán theo tháng (30 ngày)",
            "49.000 ₫ / tháng",
            null,
            IsRecommended: false,
            49_000)
    ];

    private static string DescribeBillingError(Exception exception)
    {
        if (exception is CloudApiException api)
        {
            return api.Code switch
            {
                "invalid_plan" => "Gói bản quyền đã chọn không hợp lệ hoặc chỉ dành cho hợp đồng nhà trường.",
                "sandbox_disabled" => "Chế độ mô phỏng thanh toán Sandbox chỉ hoạt động trong môi trường Demo.",
                _ => CloudErrors.Describe(exception)
            };
        }

        return CloudErrors.Describe(exception);
    }

    private void SyncSelectedPlanHighlights(PaywallPlanOption? selected)
    {
        foreach (var item in PersonalPlans)
        {
            item.IsSelected = selected is not null
                && (ReferenceEquals(item, selected)
                    || string.Equals(item.Code, selected.Code, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void ClearActiveCheckoutSession()
    {
        ActiveCheckout = null;
        QrPayload = string.Empty;
        CheckoutAmountText = string.Empty;
        CheckoutBankText = string.Empty;
        CheckoutAccountNameText = string.Empty;
        CheckoutTransferContentText = string.Empty;
        CheckoutOrderCodeText = string.Empty;
        IsSandboxCheckout = false;
    }

    private void NotifyDerivedState()
    {
        OnPropertyChanged(nameof(IsNotBusy));
        OnPropertyChanged(nameof(CanCreateCheckout));
        OnPropertyChanged(nameof(CanRedeemVoucher));
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }
}
