using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Protection;

namespace EduFocus.WPF.ViewModels;

/// <summary>
/// Shared projection of the persisted protection state for the main window,
/// Parent Mode and the tray icon. The use case owns the state machine; this
/// class only exposes it for binding and keeps every surface in sync.
/// </summary>
public sealed partial class ProtectionStatusViewModel : ObservableObject
{
    private readonly IProtectionUseCase _protection;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ProtectionHostModeOptions _hostMode;
    private readonly IWatchdogRuntimePort? _watchdogRuntime;
    private readonly IWatchdogAutoStartPort? _watchdogAutoStart;

    [ObservableProperty] private bool _isEnabled;
    [ObservableProperty] private bool _isDegraded;
    [ObservableProperty] private DateTime? _activeSessionStartedAtUtc;
    [ObservableProperty] private bool _monitoringEnabled;
    [ObservableProperty] private string _statusText = "Đang đọc trạng thái bảo vệ...";
    [ObservableProperty] private string _supervisionStatusText = "Giám sát nền: Đang kiểm tra...";
    [ObservableProperty] private bool _isSupervisionWarning;
    [ObservableProperty] private string _warningText = string.Empty;
    [ObservableProperty] private bool _hasWarning;
    [ObservableProperty] private string _remoteNoticeText = string.Empty;
    [ObservableProperty] private bool _hasRemoteNotice;
    [ObservableProperty] private string _snapshotNoticeText = string.Empty;
    [ObservableProperty] private bool _hasSnapshotNotice;
    [ObservableProperty] private bool _isBusy;

    public bool IsHealthyEnabled => IsEnabled && !IsDegraded;

    public bool ShowWarningState => !IsEnabled || IsDegraded;

    public string HeadlineText =>
        !IsEnabled
            ? "Bảo vệ đang tắt"
            : IsDegraded
                ? "Bảo vệ đang gặp sự cố"
                : "Bảo vệ đang bật";

    public string HeroBadgeText =>
        !IsEnabled
            ? "CHƯA BẬT BẢO VỆ · CHẾ ĐỘ TỰ DO"
            : IsDegraded
                ? "CẢNH BÁO · BẢO VỆ CHƯA ÁP DỤNG ĐẦY ĐỦ"
                : "ĐANG BẢO VỆ · KHÔNG GIAN TẬP TRUNG";

    public string ToggleButtonText => IsEnabled ? "Tắt bảo vệ" : "Bật bảo vệ";

    public string TrayTooltip =>
        !IsEnabled
            ? "EduFocus — Chưa bảo vệ"
            : IsDegraded
                ? "EduFocus — Bảo vệ gặp sự cố"
                : "EduFocus — Đang bảo vệ";

    public bool IsNotBusy => !IsBusy;

    public event EventHandler? TrayStateChanged;

    public ProtectionStatusViewModel(
        IProtectionUseCase protection,
        IAppLogger logger,
        TimeProvider timeProvider,
        ProtectionHostModeOptions? hostMode = null,
        IWatchdogRuntimePort? watchdogRuntime = null,
        IWatchdogAutoStartPort? watchdogAutoStart = null)
    {
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _hostMode = hostMode ?? new ProtectionHostModeOptions();
        _watchdogRuntime = watchdogRuntime;
        _watchdogAutoStart = watchdogAutoStart;
        UpdateSupervisionStatusCore(taskStatus: null);
    }

    partial void OnIsEnabledChanged(bool value) => NotifyVisualStateChanged();

    partial void OnIsDegradedChanged(bool value) => NotifyVisualStateChanged();

    private void NotifyVisualStateChanged()
    {
        OnPropertyChanged(nameof(IsHealthyEnabled));
        OnPropertyChanged(nameof(ShowWarningState));
        OnPropertyChanged(nameof(HeadlineText));
        OnPropertyChanged(nameof(HeroBadgeText));
        OnPropertyChanged(nameof(ToggleButtonText));
        OnPropertyChanged(nameof(TrayTooltip));
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsNotBusy));

    public void Apply(ProtectionOperationResult result) => Apply(result.Status, result.Warnings);

    public void NotifyRemoteCommandApplied(ProtectionOperationResult result, bool enabled)
    {
        Apply(result);
        RemoteNoticeText = enabled
            ? "Phụ huynh đã bật bảo vệ từ xa."
            : "Phụ huynh đã tắt bảo vệ từ xa.";
        HasRemoteNotice = true;
    }

    [RelayCommand]
    private void DismissRemoteNotice()
    {
        HasRemoteNotice = false;
        RemoteNoticeText = string.Empty;
    }

    public void NotifySnapshotCaptured(StudentSnapshotNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);

        var localTime = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(notice.CapturedAtUtc, DateTimeKind.Utc),
            _timeProvider.LocalTimeZone);
        var streamLabel = (notice.ScreenCaptured, notice.WebcamCaptured) switch
        {
            (true, true) => "Màn hình & Webcam",
            (true, false) => "Màn hình",
            (false, true) => "Webcam",
            _ => "Trạng thái học tập",
        };
        var deviceSuffix = string.IsNullOrWhiteSpace(notice.RequestedByDeviceName)
            ? string.Empty
            : $" từ “{notice.RequestedByDeviceName}”";

        SnapshotNoticeText =
            $"Phụ huynh vừa xem ảnh nhanh trạng thái học tập lúc {localTime:HH:mm} ({streamLabel}{deviceSuffix}). Ảnh được mã hóa đầu-cuối và tự hủy ngay sau khi xem.";
        HasSnapshotNotice = true;
    }

    [RelayCommand]
    private void DismissSnapshotNotice()
    {
        HasSnapshotNotice = false;
        SnapshotNoticeText = string.Empty;
    }

    public void Apply(ProtectionStatus status, IReadOnlyList<string> warnings)
    {
        IsEnabled = status.IsEnabled;
        IsDegraded = status.IsDegraded;
        ActiveSessionStartedAtUtc = status.ActiveSessionStartedAtUtc;
        MonitoringEnabled = status.MonitoringEnabled;
        StatusText = BuildStatusText(status);

        if (warnings.Count > 0)
        {
            SetWarnings(warnings);
        }
        else if (status.IsDegraded && !string.IsNullOrWhiteSpace(status.DegradedReason))
        {
            SetWarnings([status.DegradedReason]);
        }
        else
        {
            SetWarnings([]);
        }

        UpdateSupervisionStatusCore(taskStatus: null);
    }

    public void ReportFailure(string message)
    {
        IsDegraded = true;
        StatusText = "Trạng thái bảo vệ chưa được đồng bộ.";
        SetWarnings([message]);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Apply(await _protection.GetStatusAsync(cancellationToken), []);
            await RefreshSupervisionStatusAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Could not read the protection status.", ex);
            ReportFailure("Không thể đọc trạng thái bảo vệ. Hãy mở Parent Mode để kiểm tra.");
            UpdateSupervisionStatusCore(taskStatus: null);
        }
    }

    /// <summary>
    /// Enables or disables protection through the state machine. Callers handle
    /// <see cref="EduFocus.Ports.Protection.ProtectionEngineException"/> and
    /// <see cref="EduFocus.Ports.Security.ParentAuthorizationException"/>.
    /// </summary>
    public async Task<ProtectionOperationResult> ToggleAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;

        try
        {
            var result = IsEnabled
                ? await _protection.DisableAsync(cancellationToken)
                : await _protection.EnableAsync(cancellationToken);

            Apply(result);
            await RefreshSupervisionStatusAsync(cancellationToken);
            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<ProtectionOperationResult> RepairAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;

        try
        {
            var result = await _protection.EnableAsync(cancellationToken);
            Apply(result);
            await RefreshSupervisionStatusAsync(cancellationToken);
            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshSupervisionStatusAsync(CancellationToken cancellationToken = default)
    {
        WatchdogTaskStatus? taskStatus = null;
        if (!_hostMode.ServiceManaged && _watchdogAutoStart is not null)
        {
            try
            {
                taskStatus = await _watchdogAutoStart.GetStatusAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
            }
        }

        UpdateSupervisionStatusCore(taskStatus);
    }

    private void UpdateSupervisionStatusCore(WatchdogTaskStatus? taskStatus)
    {
        if (_hostMode.ServiceManaged)
        {
            IsSupervisionWarning = IsDegraded;
            SupervisionStatusText = IsDegraded
                ? "Giám sát nền: Dịch vụ Windows (EduFocusProtection) đang gặp cảnh báo."
                : "Giám sát nền: Dịch vụ Windows (EduFocusProtection) đang hoạt động.";
            return;
        }

        var watchdogRunning = _watchdogRuntime?.IsRunning == true;
        if (IsEnabled)
        {
            if (watchdogRunning && taskStatus?.HealthTaskRegistered == true)
            {
                IsSupervisionWarning = false;
                SupervisionStatusText =
                    "Giám sát nền: Watchdog đang hoạt động · Tác vụ Task Scheduler định kỳ đã đăng ký.";
                return;
            }

            if (watchdogRunning)
            {
                IsSupervisionWarning = false;
                SupervisionStatusText = taskStatus is { CanManageTasks: false, HealthTaskRegistered: false }
                    ? "Giám sát nền: Watchdog đang chạy (chưa đăng ký Task Scheduler — cần quyền Administrator)."
                    : "Giám sát nền: Watchdog đang hoạt động.";
                return;
            }

            IsSupervisionWarning = true;
            SupervisionStatusText =
                "Giám sát nền: Watchdog chưa chạy khi bảo vệ đang bật.";
            return;
        }

        IsSupervisionWarning = false;
        SupervisionStatusText = taskStatus?.LogonTaskRegistered == true
            ? "Giám sát nền: Tạm nghỉ khi tắt bảo vệ · Tác vụ khởi động cùng Windows đã đăng ký."
            : "Giám sát nền: Tạm nghỉ khi tắt bảo vệ (tự kích hoạt khi bật bảo vệ).";
    }

    private void SetWarnings(IReadOnlyList<string> warnings)
    {
        HasWarning = warnings.Count > 0;
        WarningText = HasWarning ? string.Join(Environment.NewLine, warnings) : string.Empty;
    }

    private string BuildStatusText(ProtectionStatus status)
    {
        if (!status.IsEnabled)
            return "Bảo vệ đang tắt. Trang web và ứng dụng trong danh sách chặn chưa bị giới hạn.";

        if (status.IsDegraded && status.ActiveSessionStartedAtUtc is null)
            return "Bảo vệ chưa thể áp dụng do sự cố hệ thống — hãy mở Parent Mode để kiểm tra hoặc thử lại.";

        if (status.ActiveSessionStartedAtUtc is not { } startedAtUtc)
            return "Bảo vệ đang bật nhưng chưa có phiên học nào đang hoạt động.";

        var localStart = TimeZoneInfo.ConvertTimeFromUtc(startedAtUtc, _timeProvider.LocalTimeZone);
        return status.IsDegraded
            ? $"Bảo vệ đang bật với cảnh báo hệ thống — phiên học bắt đầu lúc {localStart:HH:mm}."
            : $"Bảo vệ đang bật — phiên học bắt đầu lúc {localStart:HH:mm}.";
    }
}
