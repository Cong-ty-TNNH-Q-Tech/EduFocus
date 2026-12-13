using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Security;
using EduFocus.UseCases.Attention;

namespace EduFocus.WPF.ViewModels;

/// <summary>
/// Camera indicator and preflight (UC08, issue #34). Projects the supervisor
/// state, explains unavailable states with the same guidance as the camera
/// check, and lets the parent run a short in-memory check and pick the device.
/// </summary>
public sealed partial class CameraStatusViewModel : ObservableObject, IDisposable
{
    public const string DefaultFatiguePromptMessage =
        "Bạn có dấu hiệu mỏi mắt — hãy nghỉ nhìn xa 20 giây nhé";

    private static readonly TimeSpan FatiguePromptCooldown = TimeSpan.FromMinutes(10);

    private readonly ICameraSessionUseCase _camera;
    private readonly Func<ICameraCheckUseCase> _checkFactory;
    private readonly ICameraPlatformInfo _platform;
    private readonly IAppSettingsRepository _settings;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IParentAuthorizer? _authorizer;
    private readonly IAuditLogRepository? _auditLogs;
    private readonly ICorrelationContext? _correlation;
    private readonly IAttentionPipelineUseCase? _pipeline;
    private readonly IAttentionMonitorUseCase? _attentionMonitor;
    private int _previewGeneration;
    private CancellationTokenSource? _checkCts;
    private DateTimeOffset? _lastFatiguePromptAtUtc;

    [ObservableProperty] private CameraSessionState _state = CameraSessionState.Off;
    [ObservableProperty] private string _statusText = "Camera đang tắt.";
    [ObservableProperty] private string _trayStatusText = "Camera: Đang tắt";
    [ObservableProperty] private Brush _indicatorBrush = Brushes.Gray;
    [ObservableProperty] private string _guidanceText = string.Empty;
    [ObservableProperty] private CameraDeviceInfo? _selectedDevice;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isCalibratingGaze;
    [ObservableProperty] private int _calibrationCountdownSeconds;
    [ObservableProperty] private string _calibrationStatusText = "Hiệu chuẩn hướng nhìn: Mặc định (0,00; 0,00)";
    [ObservableProperty] private string _feedbackText = string.Empty;
    [ObservableProperty] private bool _feedbackIsWarning;
    [ObservableProperty] private ImageSource? _previewImage;
    [ObservableProperty] private bool _hasFatiguePrompt;
    [ObservableProperty] private string _fatiguePromptText = string.Empty;

    public CameraStatusViewModel(
        ICameraSessionUseCase camera,
        Func<ICameraCheckUseCase> checkFactory,
        ICameraPlatformInfo platform,
        IAppSettingsRepository settings,
        IAppLogger logger,
        TimeProvider timeProvider,
        IParentAuthorizer? authorizer = null,
        IAuditLogRepository? auditLogs = null,
        ICorrelationContext? correlation = null,
        IAttentionPipelineUseCase? pipeline = null,
        IAttentionMonitorUseCase? attentionMonitor = null)
    {
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        _checkFactory = checkFactory ?? throw new ArgumentNullException(nameof(checkFactory));
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _authorizer = authorizer;
        _auditLogs = auditLogs;
        _correlation = correlation;
        _pipeline = pipeline;
        _attentionMonitor = attentionMonitor;

        _camera.StateChanged += OnCameraStateChanged;
        if (_pipeline is not null)
            _pipeline.SampleProduced += OnPipelineSampleProduced;
        Refresh();
    }

    public ObservableCollection<CameraDeviceInfo> Devices { get; } = [];

    public bool HasGuidance => GuidanceText.Length > 0;

    public bool HasFeedback => FeedbackText.Length > 0;

    public bool HasPreview => PreviewImage is not null;

    public bool CanRunCheck => !IsBusy;

    public bool CanSaveDevice => !IsBusy && SelectedDevice is not null;

    public string CalibrationCountdownText => IsCalibratingGaze
        ? $"Nhìn vào tâm chấm tròn để hiệu chuẩn hướng nhìn ({CalibrationCountdownSeconds}s)..."
        : string.Empty;

    partial void OnIsCalibratingGazeChanged(bool value) =>
        OnPropertyChanged(nameof(CalibrationCountdownText));

    partial void OnCalibrationCountdownSecondsChanged(int value) =>
        OnPropertyChanged(nameof(CalibrationCountdownText));

    partial void OnGuidanceTextChanged(string value) => OnPropertyChanged(nameof(HasGuidance));

    partial void OnFeedbackTextChanged(string value) => OnPropertyChanged(nameof(HasFeedback));

    partial void OnPreviewImageChanged(ImageSource? value) => OnPropertyChanged(nameof(HasPreview));

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanRunCheck));
        OnPropertyChanged(nameof(CanSaveDevice));
    }

    partial void OnSelectedDeviceChanged(CameraDeviceInfo? value) =>
        OnPropertyChanged(nameof(CanSaveDevice));

    public void Refresh()
    {
        State = _camera.State;
        StatusText = BuildStatusText();
        TrayStatusText = BuildTrayText();
        GuidanceText = BuildGuidanceText();
        IndicatorBrush = State switch
        {
            CameraSessionState.Active => Brushes.SeaGreen,
            CameraSessionState.Starting => Brushes.Goldenrod,
            CameraSessionState.Unavailable => Brushes.IndianRed,
            _ => Brushes.Gray
        };
    }

    public void Dispose()
    {
        _camera.StateChanged -= OnCameraStateChanged;
        if (_pipeline is not null)
            _pipeline.SampleProduced -= OnPipelineSampleProduced;
        _checkCts?.Cancel();
        _checkCts?.Dispose();
        _checkCts = null;
    }

    [RelayCommand]
    private void DismissFatiguePrompt()
    {
        HasFatiguePrompt = false;
        FatiguePromptText = string.Empty;
    }

    public void NotifyFatigueDetected(FatigueIndicator indicator, DateTimeOffset observedAtUtc)
    {
        if (indicator == FatigueIndicator.None || _attentionMonitor is { IsYawnDetectionEnabled: false })
            return;

        if (_lastFatiguePromptAtUtc is { } last && observedAtUtc - last < FatiguePromptCooldown)
            return;

        _lastFatiguePromptAtUtc = observedAtUtc;
        FatiguePromptText = DefaultFatiguePromptMessage;
        HasFatiguePrompt = true;
    }

    private void OnPipelineSampleProduced(object? sender, AttentionSample sample)
    {
        if (sample.Temporal is not { Fatigue: not FatigueIndicator.None } temporal)
            return;

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            NotifyFatigueDetected(temporal.Fatigue, sample.SampledAtUtc);
        else
            dispatcher.InvokeAsync(() => NotifyFatigueDetected(temporal.Fatigue, sample.SampledAtUtc));
    }

    public void CancelCheck()
    {
        _previewGeneration++;
        PreviewImage = null;
        _checkCts?.Cancel();
    }

    [RelayCommand]
    private async Task RunCheckAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        SetFeedback("Đang kiểm tra camera trong vài giây...", false);

        var generation = ++_previewGeneration;
        _checkCts?.Cancel();
        _checkCts?.Dispose();
        var cts = new CancellationTokenSource();
        _checkCts = cts;

        try
        {
            var preview = new Progress<CameraPreviewFrame>(
                frame => ShowPreviewFrame(frame, generation));
            var result = await _checkFactory().RunAsync(preview: preview, cancellationToken: cts.Token);
            var guidance = CameraGuidance.Describe(
                result,
                _platform.SupportsMultiAppCamera,
                _camera.StoredDeviceSubstituted);

            SetFeedback(
                guidance is null
                    ? CameraGuidance.Summary(result)
                    : $"{CameraGuidance.Summary(result)} {guidance}",
                !result.IsReady);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "The camera check failed unexpectedly.", ex);
            SetFeedback("Không thể kiểm tra camera lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            if (ReferenceEquals(_checkCts, cts))
                _checkCts = null;
            cts.Dispose();
            _previewGeneration++;
            PreviewImage = null;
            IsBusy = false;
            Refresh();
        }
    }

    private void ShowPreviewFrame(CameraPreviewFrame frame, int generation)
    {
        if (generation != _previewGeneration)
            return;

        try
        {
            var bitmap = BitmapSource.Create(
                frame.Width,
                frame.Height,
                96,
                96,
                PixelFormats.Bgr24,
                null,
                frame.Bgr24,
                frame.Width * 3);
            bitmap.Freeze();
            PreviewImage = bitmap;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Attention,
                $"Could not render a camera preview frame ({ex.GetType().Name}).");
        }
    }

    [RelayCommand]
    public async Task LoadDevicesAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;

        try
        {
            var devices = await _camera.RefreshDevicesAsync();
            var storedSettings = await _settings.GetAsync();
            var storedDeviceId = storedSettings?.CameraDeviceId;
            if (storedSettings is not null)
                UpdateCalibrationStatusText(storedSettings.GazeCalibrationOffsetX, storedSettings.GazeCalibrationOffsetY);

            Devices.Clear();
            foreach (var device in devices)
                Devices.Add(device);

            SelectedDevice = storedDeviceId is null
                ? null
                : Devices.FirstOrDefault(
                    device => string.Equals(device.Id, storedDeviceId, StringComparison.OrdinalIgnoreCase));

            if (Devices.Count == 0)
            {
                SetFeedback(
                    "Không tìm thấy camera nào. Hãy kết nối webcam hoặc bật camera tích hợp rồi tải lại.",
                    true);
            }
            else if (storedDeviceId is not null && SelectedDevice is null)
            {
                SetFeedback(
                    "Camera đã lưu không còn kết nối. Hãy chọn lại camera bên dưới.",
                    true);
            }
            else
            {
                SetFeedback("Chọn camera EduFocus sẽ dùng khi giám sát.", false);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not load the camera device list.", ex);
            SetFeedback("Không thể đọc danh sách camera. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveDeviceAsync()
    {
        if (IsBusy || SelectedDevice is not { } device)
            return;

        IsBusy = true;

        try
        {
            await SaveDeviceIdAsync(device.Id);
            SetFeedback(
                $"Đã lưu camera “{device.DisplayName}”. Áp dụng từ lần giám sát tiếp theo.",
                false);
        }
        catch (ParentAuthorizationException)
        {
            SetFeedback("Phiên Parent Mode đã hết hạn. Vui lòng đăng nhập lại.", true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not save the selected camera device.", ex);
            SetFeedback("Không thể lưu camera đã chọn. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UseDefaultDeviceAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;

        try
        {
            await SaveDeviceIdAsync(null);
            SelectedDevice = null;
            SetFeedback(
                "EduFocus sẽ dùng camera mặc định của Windows từ lần giám sát tiếp theo.",
                false);
        }
        catch (ParentAuthorizationException)
        {
            SetFeedback("Phiên Parent Mode đã hết hạn. Vui lòng đăng nhập lại.", true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not clear the stored camera device.", ex);
            SetFeedback("Không thể chuyển sang camera mặc định. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task CalibrateGazeAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        IsCalibratingGaze = true;
        CalibrationCountdownSeconds = 3;
        SetFeedback("Nhìn thẳng vào tâm chấm tròn trong 3 giây để hiệu chuẩn hướng nhìn...", false);

        var generation = ++_previewGeneration;
        _checkCts?.Cancel();
        _checkCts?.Dispose();
        var cts = new CancellationTokenSource();
        _checkCts = cts;

        try
        {
            _authorizer?.EnsureAuthorized("calibrate eye gaze");

            var preview = new Progress<CameraPreviewFrame>(frame => ShowPreviewFrame(frame, generation));
            var countdown = new Progress<int>(sec => CalibrationCountdownSeconds = Math.Max(1, sec));
            var result = await _checkFactory().CalibrateGazeCenterAsync(preview, countdown, cts.Token);

            if (!result.Succeeded)
            {
                SetFeedback(result.Message, true);
                return;
            }

            await PersistGazeCalibrationAsync(result.OffsetX, result.OffsetY, isReset: false);
            UpdateCalibrationStatusText(result.OffsetX, result.OffsetY);
            SetFeedback(result.Message, false);
        }
        catch (ParentAuthorizationException)
        {
            SetFeedback("Phiên Parent Mode đã hết hạn. Vui lòng đăng nhập lại.", true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Gaze calibration failed unexpectedly.", ex);
            SetFeedback("Không thể hiệu chuẩn hướng nhìn lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            if (ReferenceEquals(_checkCts, cts))
                _checkCts = null;
            cts.Dispose();
            _previewGeneration++;
            PreviewImage = null;
            IsCalibratingGaze = false;
            IsBusy = false;
            Refresh();
        }
    }

    [RelayCommand]
    public async Task ResetGazeCalibrationAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        try
        {
            _authorizer?.EnsureAuthorized("reset eye gaze calibration");
            await PersistGazeCalibrationAsync(0.0, 0.0, isReset: true);
            UpdateCalibrationStatusText(0.0, 0.0);
            SetFeedback("Đã đặt lại hiệu chuẩn hướng nhìn về mặc định.", false);
        }
        catch (ParentAuthorizationException)
        {
            SetFeedback("Phiên Parent Mode đã hết hạn. Vui lòng đăng nhập lại.", true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not reset gaze calibration.", ex);
            SetFeedback("Không thể đặt lại hiệu chuẩn hướng nhìn.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PersistGazeCalibrationAsync(double offsetX, double offsetY, bool isReset)
    {
        var settings = await _settings.GetAsync()
            ?? throw new InvalidOperationException("Application settings are not available yet.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (now < settings.UpdatedAtUtc)
            now = settings.UpdatedAtUtc;

        if (isReset)
            settings.ResetGazeCalibrationOffset(now);
        else
            settings.SetGazeCalibrationOffset(offsetX, offsetY, now);

        if (!await _settings.UpdateGazeCalibrationAsync(
                settings.GazeCalibrationOffsetX,
                settings.GazeCalibrationOffsetY,
                now))
        {
            throw new InvalidOperationException("Application settings are not available yet.");
        }

        if (_attentionMonitor is not null)
        {
            await _attentionMonitor.RefreshSettingsAsync();
        }

        if (_auditLogs is not null)
        {
            try
            {
                await _auditLogs.AddAsync(
                    AuditLog.Record(
                        AuditActor.Parent,
                        AuditEventType.SettingsChanged,
                        isReset ? "Parent reset eye gaze calibration." : "Parent calibrated eye gaze center.",
                        now,
                        "{\"changed\":[\"gazeCalibration\"]}",
                        _correlation?.Current));
            }
            catch (Exception ex)
            {
                _logger.Warning(LogCategories.Attention, $"Could not write gaze calibration audit ({ex.GetType().Name}).");
            }
        }
    }

    private void UpdateCalibrationStatusText(double offsetX, double offsetY)
    {
        CalibrationStatusText = Math.Abs(offsetX) < 1e-4 && Math.Abs(offsetY) < 1e-4
            ? "Hiệu chuẩn hướng nhìn: Mặc định (0,00; 0,00)"
            : string.Format(
                System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),
                "Hiệu chuẩn hướng nhìn: Đã căn tâm ({0:+0.00;-0.00;0.00}; {1:+0.00;-0.00;0.00})",
                offsetX,
                offsetY);
    }

    private async Task SaveDeviceIdAsync(string? deviceId)
    {
        _authorizer?.EnsureAuthorized("save camera device");

        var settings = await _settings.GetAsync()
            ?? throw new InvalidOperationException("Application settings are not available yet.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (now < settings.UpdatedAtUtc)
            now = settings.UpdatedAtUtc;

        settings.SetCameraDevice(deviceId, now);
        if (!await _settings.UpdateCameraDeviceAsync(settings.CameraDeviceId, now))
            throw new InvalidOperationException("Application settings are not available yet.");

        if (_attentionMonitor is not null)
        {
            await _attentionMonitor.RefreshSettingsAsync();
        }

        if (_auditLogs is not null)
        {
            try
            {
                await _auditLogs.AddAsync(
                    AuditLog.Record(
                        AuditActor.Parent,
                        AuditEventType.SettingsChanged,
                        "Parent updated camera device selection.",
                        now,
                        "{\"changed\":[\"camera\"]}",
                        _correlation?.Current));
            }
            catch (Exception ex)
            {
                _logger.Warning(LogCategories.Attention, $"Could not write camera device audit ({ex.GetType().Name}).");
            }
        }
    }

    private async Task<string?> ReadStoredDeviceIdAsync()
    {
        try
        {
            var settings = await _settings.GetAsync();
            return settings?.CameraDeviceId;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Attention, "Could not read the stored camera device.", ex);
            return null;
        }
    }

    private void SetFeedback(string message, bool isWarning)
    {
        FeedbackText = message;
        FeedbackIsWarning = isWarning;
    }

    private void OnCameraStateChanged(object? sender, EventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.CheckAccess())
            Refresh();
        else
            dispatcher.InvokeAsync(Refresh);
    }

    private string BuildGuidanceText()
    {
        if (State == CameraSessionState.Unavailable)
        {
            return CameraGuidance.Describe(
                CameraProblemMapper.FromFailure(_camera.LastFailure),
                _platform.SupportsMultiAppCamera,
                _camera.StoredDeviceSubstituted) ?? string.Empty;
        }

        if (State == CameraSessionState.Active && _camera.StoredDeviceSubstituted)
            return CameraGuidance.SubstitutedDeviceNote;

        return string.Empty;
    }

    private string BuildTrayText() => State switch
    {
        CameraSessionState.Active => "Camera: Đang hoạt động",
        CameraSessionState.Starting => "Camera: Đang mở",
        CameraSessionState.Unavailable => "Camera: Không khả dụng",
        _ => "Camera: Đang tắt"
    };

    private string BuildStatusText() => State switch
    {
        CameraSessionState.Active =>
            "Camera đang hoạt động — khung hình chỉ được xử lý trong bộ nhớ và không được lưu lại.",
        CameraSessionState.Starting =>
            "Đang mở camera...",
        CameraSessionState.Unavailable => _camera.LastFailure switch
        {
            CameraFailureKind.PermissionDenied =>
                "Windows đã chặn quyền truy cập camera. Hãy bật quyền Camera cho EduFocus trong Cài đặt Windows.",
            CameraFailureKind.NotFound =>
                "Không tìm thấy camera. Hãy kết nối camera và kiểm tra lại.",
            CameraFailureKind.Busy =>
                "Camera đang được ứng dụng khác sử dụng. EduFocus sẽ thử lại sau ít phút.",
            CameraFailureKind.Disconnected =>
                "Camera đã bị ngắt kết nối. EduFocus sẽ thử lại sau ít phút.",
            CameraFailureKind.Timeout =>
                "Camera không phản hồi. EduFocus sẽ thử lại sau ít phút.",
            CameraFailureKind.NotStarted =>
                "Camera chưa được khởi động.",
            _ =>
                "Không thể mở camera. EduFocus sẽ thử lại sau ít phút."
        },
        _ =>
            "Camera đang tắt."
    };
}
