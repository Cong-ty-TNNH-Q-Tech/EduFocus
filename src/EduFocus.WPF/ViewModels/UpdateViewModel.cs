using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Protection;
using EduFocus.WPF.Services;

namespace EduFocus.WPF.ViewModels;

public partial class UpdateViewModel : ObservableObject
{
    private readonly UpdaterService _updater;
    private readonly IAppSettingsRepository _settings;
    private readonly IParentAuthorizer? _authorizer;
    private readonly IProtectionUseCase? _protection;
    private readonly AppExitState? _exitState;
    private readonly IAppLogger? _logger;
    private readonly ProtectionHostModeOptions? _hostMode;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndInstallCommand))]
    private bool _isChecking;

    [ObservableProperty] private bool _isUpdateAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndInstallCommand))]
    private bool _isDownloading;

    [ObservableProperty] private int  _downloadProgress;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _latestVersion = string.Empty;
    [ObservableProperty] private string _releaseNotes  = string.Empty;

    private ReleaseInfo? _pendingRelease;

    public string CurrentVersion => UpdaterService.CurrentVersion;

    public bool CanInteract => !IsChecking && !IsDownloading;

    public UpdateViewModel(
        UpdaterService updater,
        IAppSettingsRepository settings,
        IParentAuthorizer? authorizer = null,
        IProtectionUseCase? protection = null,
        AppExitState? exitState = null,
        IAppLogger? logger = null,
        ProtectionHostModeOptions? hostMode = null)
    {
        _updater = updater;
        _settings = settings;
        _authorizer = authorizer;
        _protection = protection;
        _exitState = exitState;
        _logger = logger;
        _hostMode = hostMode;
    }

    [RelayCommand(CanExecute = nameof(CanInteract))]
    public async Task CheckForUpdateAsync()
    {
        if (IsChecking || IsDownloading)
            return;

        IsChecking      = true;
        IsUpdateAvailable = false;
        HasError        = false;
        StatusMessage   = "Đang kiểm tra cập nhật...";
        try
        {
            var settings = await _settings.GetAsync();
            if (settings?.UpdateCheckEnabled != true)
            {
                StatusMessage = "Kiểm tra cập nhật đang tắt. Bật trong Dữ liệu & Quyền riêng tư.";
                return;
            }

            _pendingRelease = await _updater.CheckForUpdateAsync();
            if (_pendingRelease != null)
            {
                LatestVersion     = _pendingRelease.Version;
                ReleaseNotes      = _pendingRelease.ReleaseNotes;
                IsUpdateAvailable = true;
                StatusMessage     = $"Phiên bản mới: v{_pendingRelease.Version}";
            }
            else
            {
                StatusMessage = $"Đang dùng phiên bản mới nhất (v{CurrentVersion})";
            }
        }
        catch (Exception ex)
        {
            HasError = true;
            _logger?.Warning(LogCategories.App, $"Update check surfaced error to UI: {ex.Message}");
            StatusMessage = $"Không thể kiểm tra cập nhật: {ex.Message}";
        }
        finally
        {
            IsChecking = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInteract))]
    public async Task DownloadAndInstallAsync()
    {
        if (_pendingRelease == null || IsChecking || IsDownloading)
            return;

        var settings = await _settings.GetAsync();
        if (settings?.UpdateCheckEnabled != true)
        {
            StatusMessage = "Kiểm tra cập nhật đang tắt. Bật trong Dữ liệu & Quyền riêng tư.";
            return;
        }

        if (_authorizer is null || !_authorizer.IsAuthenticated)
        {
            StatusMessage = "Vui lòng mở Parent Mode → Quyền riêng tư & dữ liệu (nhập PIN phụ huynh) để tải và cài đặt bản cập nhật.";
            return;
        }

        using var sessionScope = _authorizer.BeginActiveScope();

        IsDownloading   = true;
        StatusMessage   = "Đang tải về...";
        DownloadProgress = 0;

        var progress = new Progress<int>(p =>
        {
            DownloadProgress = p;
            StatusMessage    = $"Đang tải... {p}%";
            _authorizer.RecordActivity();
        });

        var protectionDisabledForUpdate = false;
        try
        {
            await _updater.DownloadAndApplyAsync(
                _pendingRelease,
                progress,
                beforeRestartAsync: async () =>
                {
                    _authorizer.RecordActivity();
                    StatusMessage = "Đang cài đặt và khởi động lại...";

                    // When EduFocus.Service manages protection (ServiceManaged == true), NEVER persist
                    // ProtectionEnabled = false into SQLite on MSI upgrade (#206): keep AppSettings fail-closed
                    // so the upgraded Windows Service automatically restores active protection on startup!
                    if (_hostMode?.ServiceManaged == true)
                        return;

                    var latestSettings = await _settings.GetAsync();
                    if (latestSettings?.ProtectionEnabled == true && _protection is not null)
                    {
                        var preservedSource = latestSettings.ProtectionSource == Domain.Enums.ProtectionSource.None
                            ? Domain.Enums.ProtectionSource.Manual
                            : latestSettings.ProtectionSource;

                        // Tear down the in-process hosts/proxy engine cleanly before EduFocus.exe
                        // exits for msiexec, then re-persist ProtectionEnabled = true fail-closed
                        // so the relaunched app (even after an MSI failure/rollback) or the upgraded
                        // Windows Service automatically restores active protection on startup (#230).
                        await _protection.DisableForExitAsync();
                        protectionDisabledForUpdate = true;
                        await _settings.SetProtectionEnabledAsync(preservedSource, DateTime.UtcNow);
                    }
                });
        }
        catch (Exception ex)
        {
            _exitState?.RevokeExitApproval();
            if (protectionDisabledForUpdate && _protection is not null)
            {
                try
                {
                    await _protection.EnableAsync();
                }
                catch (Exception restoreEx)
                {
                    _logger?.Error(
                        LogCategories.App,
                        $"Failed to restore protection after aborted update shutdown: {restoreEx.Message}",
                        restoreEx);
                }
            }

            HasError = true;
            _logger?.Error(LogCategories.App, $"Update install failed: {ex.Message}", ex);
            StatusMessage = $"Lỗi cài đặt: {ex.Message}";
        }
        finally
        {
            if (_exitState?.IsExitApproved != true)
                IsDownloading = false;
        }
    }
}
