using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using EduFocus.Domain.Attention;
using EduFocus.Domain.Protection;
using EduFocus.Infrastructure;
using EduFocus.Infrastructure.Attention;
using EduFocus.Infrastructure.Attention.Camera;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Infrastructure.Logging;
using EduFocus.Infrastructure.Protection.Certificates;
using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Infrastructure.Watchdog;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Attention;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.SqliteDataAccess.Persistence;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.UseCases.Activity;
using EduFocus.UseCases.Attention;
using EduFocus.UseCases.Auth;
using EduFocus.UseCases.Blocking;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Licensing;
using EduFocus.UseCases.Lifecycle;
using EduFocus.UseCases.Onboarding;
using EduFocus.UseCases.Privacy;
using EduFocus.UseCases.Protection;
using EduFocus.UseCases.Reports;
using EduFocus.UseCases.Retention;
using EduFocus.UseCases.Schedule;
using EduFocus.UseCases.Sessions;
using EduFocus.UseCases.Watchdog;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EduFocus.WPF;

public partial class App : Application
{
    private const uint RestartNoCrash = 0x1;
    private const uint RestartNoHang = 0x2;

    public static ServiceProvider Services { get; private set; } = null!;
    private static System.Threading.Mutex? _mutex;
    private static bool _ownsMutex;
    private static IDisposable? _correlationScope;
    private IDisposable? _installerShutdownListener;
    private System.Threading.EventWaitHandle? _uiSessionBeacon;
    private static volatile bool _isConsoleSessionActive = true;
    private bool _sessionSwitchSubscribed;
    private bool _startupCompleted;
    private bool _trayStarted;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterApplicationRestart(string? pwzCommandline, uint dwFlags);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        this.DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        try
        {
            var command = WatchdogCommandLine.Parse(e.Args);
            if (command.Mode != WatchdogCommandMode.App)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                await RunWatchdogCommandAsync(command);
                return;
            }

            try
            {
                _mutex = new System.Threading.Mutex(true, WatchdogNames.AppInstanceMutex, out _ownsMutex);
            }
            catch (UnauthorizedAccessException)
            {
                _ownsMutex = false;
            }

            if (!_ownsMutex)
            {
                MessageBox.Show("Ứng dụng EduFocus đang được chạy.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                Application.Current.Shutdown();
                return;
            }

            TryRegisterForRestartManager();
            _installerShutdownListener = InstallerShutdownSignal.TryCreateListener(OnInstallerShutdownSignaled);

            var serviceManaged = ServiceInstallationProbe.IsServiceManaged();
            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection, serviceManaged);
            Services = serviceCollection.BuildServiceProvider();

            var correlation = Services.GetRequiredService<ICorrelationContext>();
            _correlationScope = correlation.BeginScope(Guid.NewGuid());

            var logger = Services.GetRequiredService<IAppLogger>();
            logger.Info(LogCategories.App, "====== EduFocus started ======");

            // Keep the app alive while OnboardingWindow closes before MainWindow is created.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var onboardingWindow = Services.GetRequiredService<OnboardingWindow>();
            if (onboardingWindow.ShowDialog() != true)
            {
                logger.Info(LogCategories.App, "Onboarding was not completed; exiting.");
                Shutdown();
                return;
            }

            if (serviceManaged)
                await StartServiceManagedAsync(logger);
            else
                await StartStandaloneAsync(logger);

            var mainWindow = Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();

            Services.GetRequiredService<TrayIconService>().Start();
            _trayStarted = true;

            StartInteractiveUiSessionBeacon();

            if (!serviceManaged)
            {
                Services.GetRequiredService<CloudSyncWorker>().Start();
                Services.GetRequiredService<CloudCommandWorker>().Start();
                Services.GetRequiredService<CloudEventSchedulerService>().Start();
                await Services.GetRequiredService<CloudEventSchedulerService>().PublishStartupAsync();
                Services.GetRequiredService<ScheduleSchedulerService>().Start();
                Services.GetRequiredService<RetentionSchedulerService>().Start();
            }
            else
            {
                Services.GetRequiredService<CloudCommandWorker>().Start();
                Services.GetRequiredService<ServiceCloudWakeNotifier>().NotifyNewEvent();
            }

            _ = Task.Run(() =>
            {
                try
                {
                    Services?.GetService<UpdaterService>()?.CleanupStaleStagingDirectories();
                }
                catch (ObjectDisposedException)
                {
                }
            });

            _startupCompleted = true;
        }
        catch (Exception ex)
        {
            try
            {
                Services?.GetService<IAppLogger>()?.Error(LogCategories.App, "Application startup failed.", ex);
            }
            catch { }

            MessageBox.Show(
                "Không thể khởi động EduFocus. Vui lòng thử chạy lại với quyền quản trị.",
                "Lỗi khởi động EduFocus",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>
    /// Standalone composition: this process owns protection, the schedule and
    /// the watchdog. The order keeps the persisted ON state recoverable: seed
    /// rules, reconcile the engine, evaluate the schedule, then synchronize the
    /// supervisor before any window shows.
    /// </summary>
    private static async Task StartStandaloneAsync(IAppLogger logger)
    {
        // Publish the liveness beacon before the watchdog can be spawned so its
        // first tick already sees a fresh heartbeat.
        Services.GetRequiredService<WatchdogHeartbeatPublisher>().Start();

        // Install or upgrade the built-in rules before protection starts so the
        // first reconcile already sees the default blocklist.
        try
        {
            var seed = await Services.GetRequiredService<IBlockRuleSeedUseCase>().EnsureSeededAsync();
            if (seed.Changed)
            {
                logger.Info(
                    LogCategories.Protection,
                    FormattableString.Invariant(
                        $"Built-in block rules v{seed.SeedVersion} seeded: {seed.Added} added, {seed.Updated} updated."));
            }
        }
        catch (Exception ex)
        {
            logger.Error(LogCategories.Protection, "Built-in block rule seeding failed.", ex);
        }

        // Restore protection before any UI shows so the tray, window and
        // persisted state never disagree after a crash or restart.
        var protectionMonitor = Services.GetRequiredService<ProtectionStatusViewModel>();
        try
        {
            var reconciled = await Services.GetRequiredService<IProtectionUseCase>().ReconcileAsync();
            protectionMonitor.Apply(reconciled);
        }
        catch (Exception ex)
        {
            logger.Error(LogCategories.Protection, "Protection reconciliation at startup failed.", ex);
            protectionMonitor.ReportFailure(
                "Không thể khôi phục trạng thái bảo vệ sau khi khởi động. Hãy mở Parent Mode để kiểm tra.");
        }

        // Warm the offline Ed25519 license lease cache before monitoring starts.
        try
        {
            await Services.GetRequiredService<ILicenseEntitlementUseCase>().GetCurrentStatusAsync();
        }
        catch (Exception ex)
        {
            logger.Warning(LogCategories.Cloud, $"Could not warm local license cache at startup ({ex.GetType().Name}).");
        }

        // Apply the schedule once before any UI shows so a window that started
        // while the app was closed is reflected in the tray and main window.
        await Services.GetRequiredService<ScheduleSchedulerService>().EvaluateNowAsync();

        // Startup reconcile also installs/repairs the watchdog tasks and the
        // supervisor process; later protection transitions go through the
        // protection decorator.
        try
        {
            await Services.GetRequiredService<IWatchdogCoordinator>().SynchronizeAsync();
        }
        catch (Exception ex)
        {
            logger.Error(LogCategories.Watchdog, "Watchdog startup synchronization failed.", ex);
        }
    }

    /// <summary>
    /// Service composition: the Windows service owns the engine, heartbeat,
    /// session, schedule and retention. This process only projects the remote
    /// status and runs the session-bound camera/activity overlay, so it removes
    /// watchdog artifacts from older installs and never starts a local engine.
    /// </summary>
    private static async Task StartServiceManagedAsync(IAppLogger logger)
    {
        try
        {
            await Services
                .GetRequiredService<IWatchdogCoordinator>()
                .SynchronizeAsync();
        }
        catch (Exception ex)
        {
            logger.Error(
                LogCategories.Watchdog,
                "Could not synchronize auto-start scheduled tasks in service mode.",
                ex);
        }

        try
        {
            if (!await Services
                    .GetRequiredService<IWatchdogRuntimePort>()
                    .RequestStopAsync(TimeSpan.FromSeconds(5)))
            {
                logger.Warning(
                    LogCategories.Watchdog,
                    "A legacy watchdog process did not stop within the wait time in service mode.");
            }
        }
        catch (Exception ex)
        {
            logger.Error(
                LogCategories.Watchdog,
                "Could not stop the legacy watchdog process in service mode.",
                ex);
        }

        try
        {
            await Services.GetRequiredService<ILicenseEntitlementUseCase>().GetCurrentStatusAsync();
        }
        catch (Exception ex)
        {
            logger.Warning(LogCategories.Cloud, $"Could not warm local license cache in service mode ({ex.GetType().Name}).");
        }

        var poller = Services.GetRequiredService<ServiceStatusPoller>();
        await poller.RefreshOnceAsync();
        poller.Start();
    }

    private static void ConfigureServices(IServiceCollection services, bool serviceManaged)
    {
        services.AddInfrastructureServices();
        services.AddSingleton(new ProtectionHostModeOptions { ServiceManaged = serviceManaged });

        services.AddSingleton(new EduFocusDatabaseOptions
        {
            ProtectDataDirectory = Environment.IsPrivilegedProcess
        });
        services.AddSingleton<IDatabaseKeyStore, DatabaseKeyStore>();
        services.AddSingleton<SqliteDbContextFactory>();
        services.AddSingleton<SqliteDatabaseInitializer>();
        services.AddSingleton<IAppSettingsRepository, SqliteAppSettingsRepository>();
        services.AddSingleton<IParentCredentialRepository, SqliteParentCredentialRepository>();
        services.AddSingleton<IAuditLogRepository, SqliteAuditLogRepository>();
        services.AddSingleton<IStudySessionRepository, SqliteStudySessionRepository>();
        services.AddSingleton<IAttentionEventRepository, SqliteAttentionEventRepository>();
        services.AddSingleton<IScheduleWindowRepository, SqliteScheduleWindowRepository>();
        services.AddSingleton<IBlockRuleRepository, SqliteBlockRuleRepository>();
        services.AddSingleton<IBlockedAttemptRepository, SqliteBlockedAttemptRepository>();
        services.AddSingleton<IActivitySampleRepository, SqliteActivitySampleRepository>();
        services.AddSingleton<IRetentionRepository, SqliteRetentionRepository>();
        services.AddSingleton<IPrivacyDataRepository, SqlitePrivacyDataRepository>();
        services.AddSingleton<ICloudLinkRepository, SqliteCloudLinkRepository>();
        services.AddSingleton<ICloudOutboxRepository, SqliteCloudOutboxRepository>();
        services.AddSingleton<ICloudExecutedCommandRepository, SqliteCloudExecutedCommandRepository>();
        services.AddSingleton<ICloudTrustedDeviceRepository, SqliteCloudTrustedDeviceRepository>();
        services.AddSingleton<ILicenseLeaseRepository, SqliteLicenseLeaseRepository>();
        // The optional cloud relay stays inert until the parent enables it;
        // resolving these singletons performs no network access. Per-request
        // timeouts are enforced inside CloudSyncClient (15s regular, 40s long-poll).
        services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        });
        services.AddSingleton<ICloudSyncPort>(provider => new CloudSyncClient(
            provider.GetRequiredService<HttpClient>(),
            typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"));
        services.AddSingleton<ILicenseTokenVerifierPort>(_ =>
            Ed25519LicenseTokenVerifierAdapter.CreateForHost(typeof(App).Assembly));
        services.AddSingleton<ILicenseEntitlementUseCase, LicenseEntitlementService>();
        if (serviceManaged)
        {
            services.AddSingleton<ServiceCloudWakeNotifier>();
            services.AddSingleton<ICloudOutboxNotifier>(provider =>
                provider.GetRequiredService<ServiceCloudWakeNotifier>());
        }
        else
        {
            services.AddSingleton(provider => new CloudSyncWorker(
                provider.GetRequiredService<ICloudLinkRepository>(),
                provider.GetRequiredService<ICloudOutboxRepository>(),
                provider.GetRequiredService<ICloudSyncPort>(),
                provider.GetRequiredService<IAuditLogRepository>(),
                provider.GetRequiredService<ICorrelationContext>(),
                provider.GetRequiredService<IAppLogger>(),
                provider.GetRequiredService<TimeProvider>(),
                licenseEntitlements: provider.GetRequiredService<ILicenseEntitlementUseCase>(),
                cloudLinks: provider.GetRequiredService<ICloudLinkUseCase>()));
            services.AddSingleton<ICloudOutboxNotifier>(provider =>
                provider.GetRequiredService<CloudSyncWorker>());
        }

        services.AddSingleton<ICloudLinkUseCase>(provider => new CloudLinkService(
            provider.GetRequiredService<ICloudLinkRepository>(),
            provider.GetRequiredService<ICloudOutboxRepository>(),
            provider.GetRequiredService<ICloudSyncPort>(),
            provider.GetRequiredService<IParentAuthorizer>(),
            provider.GetRequiredService<IAuditLogRepository>(),
            provider.GetRequiredService<ICorrelationContext>(),
            provider.GetRequiredService<IAppLogger>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ICloudExecutedCommandRepository>(),
            () =>
            {
                provider.GetService<ILicenseEntitlementUseCase>()?.InvalidateCache();
                if (serviceManaged)
                    provider.GetService<ServiceCloudWakeNotifier>()?.NotifyNewEvent();
                else
                    provider.GetService<CloudSyncWorker>()?.NotifyNewEvent();
                provider.GetService<CloudCommandWorker>()?.NotifyLinkChanged();
            },
            provider.GetRequiredService<ILicenseLeaseRepository>(),
            provider.GetRequiredService<ILicenseEntitlementUseCase>(),
            provider.GetRequiredService<ICloudTrustedDeviceRepository>()));
        services.AddSingleton<ICloudOutboxUseCase, CloudOutboxService>();
        services.AddSingleton<ICloudEventSink, CloudEventSink>();
        services.AddSingleton<CloudDailySummaryProducer>();
        services.AddSingleton<CloudProtectionStateProducer>();
        services.AddSingleton<CloudActivityEventProducer>();
        services.AddSingleton<CloudSessionActivityReportProducer>();
        services.AddSingleton<CloudAttentionAlertProducer>();
        services.AddSingleton<IAttentionStateObserver>(provider =>
            provider.GetRequiredService<CloudAttentionAlertProducer>());
        services.AddSingleton<CloudSecurityAlertProducer>();
        services.AddSingleton<CloudBlockedAttemptProducer>();
        services.AddSingleton<IScreenSnapshotPort, WindowsScreenSnapshotCapturer>();
        services.AddSingleton<ICameraSnapshotEncoderPort, OpenCvCameraSnapshotEncoder>();
        services.AddSingleton<ILiveSnapshotCommandExecutor>(provider => new LiveSnapshotCommandExecutor(
            provider.GetRequiredService<IProtectionUseCase>(),
            provider.GetRequiredService<ILicenseEntitlementUseCase>(),
            provider.GetRequiredService<ICloudTrustedDeviceRepository>(),
            provider.GetRequiredService<ICloudSyncPort>(),
            provider.GetRequiredService<IScreenSnapshotPort>(),
            provider.GetRequiredService<ICameraSessionUseCase>(),
            provider.GetRequiredService<ICameraSnapshotEncoderPort>(),
            provider.GetRequiredService<IAuditLogRepository>(),
            provider.GetRequiredService<ICorrelationContext>(),
            provider.GetRequiredService<IAppLogger>(),
            provider.GetRequiredService<TimeProvider>(),
            onStudentSnapshotCaptured: notice =>
            {
                Current?.Dispatcher.InvokeAsync(() =>
                {
                    var protectionVm = provider.GetService<ProtectionStatusViewModel>();
                    protectionVm?.NotifySnapshotCaptured(notice);
                    if (protectionVm is not null)
                    {
                        provider.GetService<TrayIconService>()?.NotifyRemoteSnapshotCaptured(protectionVm.SnapshotNoticeText);
                    }

                    _ = provider.GetService<DashboardViewModel>()?.RefreshAsync();
                });
            }));

        services.AddSingleton(provider => new CloudCommandWorker(
            provider.GetRequiredService<ICloudLinkRepository>(),
            provider.GetRequiredService<ICloudExecutedCommandRepository>(),
            provider.GetRequiredService<ICloudSyncPort>(),
            provider.GetRequiredService<IProtectionUseCase>(),
            provider.GetRequiredService<IParentAuthorizer>(),
            provider.GetRequiredService<IMonotonicClockPort>(),
            provider.GetRequiredService<IAuditLogRepository>(),
            provider.GetRequiredService<ICorrelationContext>(),
            provider.GetRequiredService<IAppLogger>(),
            provider.GetRequiredService<TimeProvider>(),
            onRemoteCommandApplied: serviceManaged
                ? null
                : (result, enabled) =>
                {
                    Current?.Dispatcher.InvokeAsync(() =>
                    {
                        provider.GetService<ProtectionStatusViewModel>()?.NotifyRemoteCommandApplied(result, enabled);
                        provider.GetService<TrayIconService>()?.NotifyRemoteProtectionChanged(enabled);
                        _ = provider.GetService<DashboardViewModel>()?.RefreshAsync();
                    });
                },
            snapshotExecutor: provider.GetRequiredService<ILiveSnapshotCommandExecutor>(),
            pollFilter: serviceManaged ? CloudCommandPollFilter.SnapshotOnly : CloudCommandPollFilter.All,
            pollFilterResolver: serviceManaged
                ? new Func<CloudCommandPollFilter>(() => _isConsoleSessionActive
                    ? CloudCommandPollFilter.SnapshotOnly
                    : CloudCommandPollFilter.Paused)
                : null));
        services.AddSingleton<ISystemPowerEventPort, WindowsSystemPowerEventPort>();
        services.AddSingleton(new StudySessionHeartbeatOptions());
        services.AddSingleton<IStudySessionHeartbeatUseCase, StudySessionHeartbeatService>();
        services.AddSingleton(new ActivityTrackingOptions());
        services.AddSingleton<IBrowserUrlProviderPort, UiAutomationBrowserUrlProvider>();
        services.AddSingleton<IActivityUseCase, ActivityTrackingService>();
        services.AddSingleton<ICameraDeviceCatalog, WindowsCameraDeviceCatalog>();
        services.AddSingleton(new CameraPortOptions());
        services.AddSingleton<ICameraPort, OpenCvCameraPort>();
        services.AddSingleton(new CameraOptions());
        services.AddSingleton<ICameraSessionUseCase, CameraSessionService>();
        services.AddSingleton<ICameraPlatformInfo, WindowsCameraPlatformInfo>();
        services.AddSingleton(new CameraCheckOptions());
        services.AddSingleton<ICameraCheckUseCase, CameraCheckService>();
        // The check needs the inference model; resolve it only when a parent
        // actually runs a check so a missing model cannot break startup.
        services.AddSingleton<Func<ICameraCheckUseCase>>(provider =>
            () => provider.GetRequiredService<ICameraCheckUseCase>());
        services.AddSingleton(provider =>
        {
            var licensing = provider.GetRequiredService<ILicenseEntitlementUseCase>();
            return new AttentionAnalyzerOptions(
                ExpectedFaceMeshModelSha256: EduFocus.Infrastructure.Attention.Detection.OnnxFaceMeshIrisExtractor.DefaultExpectedModelSha256,
                IsAdvancedAttentionEntitled: () =>
                    licensing.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi));
        });
        services.AddSingleton(AttentionPipelineOptions.Default);
        services.AddSingleton<IAttentionFrameAnalyzer>(provider =>
            AttentionAnalyzerFactory.CreateLazy(
                "yunet",
                provider.GetRequiredService<AttentionAnalyzerOptions>(),
                Path.Combine(AppContext.BaseDirectory, "models"),
                provider.GetRequiredService<IAppLogger>()));
        services.AddSingleton<IAttentionPipelineUseCase, AttentionPipelineService>();
        services.AddSingleton(new AttentionThresholds());
        services.AddSingleton(AttentionMonitoringOptions.Default);
        services.AddSingleton<IAttentionMonitorUseCase, AttentionMonitorService>();
        services.AddSingleton(BuiltInRuleCatalog.Default);
        services.AddSingleton<IBlockRuleSeedUseCase, BlockRuleSeedService>();
        services.AddSingleton<IBlockRuleUseCase, BlockRuleService>();
        services.AddSingleton<IParentAuthUseCase, ParentAuthUseCase>();
        services.AddSingleton<ParentSessionState>();
        services.AddSingleton<IParentAuthorizer>(provider => provider.GetRequiredService<ParentSessionState>());
        services.AddSingleton<IParentModeUseCase, ParentModeService>();
        services.AddSingleton<IOnboardingUseCase, OnboardingService>();
        services.AddSingleton(new WatchdogOptions());
        services.AddSingleton<IWatchdogCoordinator, WatchdogCoordinator>();

        if (serviceManaged)
        {
            // The service is the only protection owner. The client verifies the
            // pipe server image and requires a local Parent Mode session before
            // it sends a parent command.
            services.AddSingleton(new ServiceControlClientOptions
            {
                ExpectedServerImagePath = Path.Combine(
                    AppContext.BaseDirectory,
                    ServiceIdentity.ServiceExecutableName)
            });
            services.AddSingleton(provider => new ServiceControlClient(
                provider.GetRequiredService<ServiceControlClientOptions>(),
                provider.GetRequiredService<IParentAuthorizer>()));
            services.AddSingleton<IServiceControlClient>(provider =>
                provider.GetRequiredService<ServiceControlClient>());
            services.AddSingleton<ServiceMonitoringCoordinator>();
            services.AddSingleton<IProtectionUseCase>(provider =>
                new ServiceMonitoredProtectionUseCase(
                    provider.GetRequiredService<ServiceControlClient>(),
                    provider.GetRequiredService<ServiceMonitoringCoordinator>(),
                    provider.GetRequiredService<IParentAuthorizer>()));
            services.AddSingleton(provider => new ServiceStatusPoller(
                provider.GetRequiredService<IProtectionUseCase>(),
                provider.GetRequiredService<ProtectionStatusViewModel>(),
                provider.GetRequiredService<ServiceMonitoringCoordinator>(),
                provider.GetRequiredService<IAppLogger>(),
                provider.GetRequiredService<ServiceControlClient>(),
                provider.GetRequiredService<TimeProvider>(),
                onRemoteCommandObserved: (result, enabled) =>
                {
                    Current?.Dispatcher.InvokeAsync(() =>
                    {
                        provider.GetService<ProtectionStatusViewModel>()?.NotifyRemoteCommandApplied(result, enabled);
                        provider.GetService<TrayIconService>()?.NotifyRemoteProtectionChanged(enabled);
                        _ = provider.GetService<DashboardViewModel>()?.RefreshAsync();
                    });
                }));
        }
        else
        {
            services.AddSingleton<ProtectionService>();
            services.AddSingleton<IProtectionUseCase>(provider =>
                new CloudEventProtectionDecorator(
                    new WatchdogAwareProtectionService(
                        provider.GetRequiredService<ProtectionService>(),
                        provider.GetRequiredService<IWatchdogCoordinator>()),
                    provider.GetRequiredService<CloudDailySummaryProducer>(),
                    provider.GetRequiredService<ICloudEventSink>(),
                    provider.GetRequiredService<IAppLogger>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<CloudSessionActivityReportProducer>(),
                    provider.GetRequiredService<IStudySessionRepository>(),
                    provider.GetRequiredService<CloudProtectionStateProducer>(),
                    provider.GetRequiredService<IParentAuthorizer>()));
        }
        services.AddSingleton<IDashboardUseCase, DashboardService>();
        services.AddSingleton<IReportUseCase, ReportService>();
        services.AddSingleton<IReportExportUseCase, ReportExportService>();
        services.AddSingleton<IScheduleUseCase, ScheduleService>();
        services.AddSingleton(new RetentionOptions());
        services.AddSingleton<IRetentionUseCase, RetentionService>();
        services.AddSingleton(new DataDeletionOptions());
        services.AddSingleton<IPrivacySettingsUseCase, PrivacySettingsService>();
        services.AddSingleton<IDataDeletionUseCase, DataDeletionService>();
        services.AddSingleton<IAppLifecycleUseCase>(provider => new AppLifecycleService(
            provider.GetRequiredService<IParentModeUseCase>(),
            provider.GetRequiredService<IProtectionUseCase>(),
            provider.GetRequiredService<IStudySessionRepository>(),
            provider.GetRequiredService<IStudySessionHeartbeatUseCase>(),
            provider.GetRequiredService<IActivityUseCase>(),
            provider.GetRequiredService<IAttentionPipelineUseCase>(),
            provider.GetRequiredService<IAttentionMonitorUseCase>(),
            provider.GetRequiredService<IAppSettingsRepository>(),
            provider.GetRequiredService<IAuditLogRepository>(),
            provider.GetRequiredService<ICorrelationContext>(),
            provider.GetRequiredService<IAppLogger>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ProtectionHostModeOptions>(),
            provider.GetRequiredService<IAttentionEventRepository>(),
            provider.GetRequiredService<IWatchdogRuntimePort>(),
            stopRemoteCommandsAsync: (timeout, ct) =>
                provider.GetService<CloudCommandWorker>()?.StopAsync(timeout, ct) ?? Task.CompletedTask));
        services.AddSingleton<DatabaseBootstrapper>();

        services.AddSingleton(UpdaterTrustOptions.FromAssemblyMetadata());
        services.AddSingleton<IUpdatePackageVerifier, WindowsAuthenticodePackageVerifier>();
        services.AddSingleton(provider => new UpdaterService(
            provider.GetRequiredService<AppExitState>(),
            provider.GetRequiredService<IAppLogger>(),
            provider.GetRequiredService<UpdaterTrustOptions>(),
            provider.GetRequiredService<IUpdatePackageVerifier>()));
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<ProtectionStatusViewModel>();
        services.AddSingleton<CameraStatusViewModel>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<ReportViewModel>();
        services.AddSingleton<ScheduleViewModel>();
        services.AddSingleton<BlocklistViewModel>();
        services.AddSingleton<PrivacyViewModel>();
        services.AddSingleton<CloudLinkViewModel>();
        services.AddSingleton<IFocusAudioPort, FocusAudioPlayer>();
        services.AddSingleton<FocusAudioViewModel>();
        services.AddSingleton<IClipboardService, WindowsClipboardService>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<ScheduleSchedulerService>();
        if (!serviceManaged)
            services.AddSingleton<CloudEventSchedulerService>();
        services.AddSingleton<RetentionSchedulerService>();
        services.AddSingleton<AppExitState>();
        services.AddSingleton<MainWindow>();
        services.AddTransient<ParentModeViewModel>();
        services.AddTransient<ParentModeWindow>();
        services.AddTransient<OnboardingViewModel>();
        services.AddTransient<OnboardingWindow>();
        services.AddTransient<ExitViewModel>();
        services.AddTransient<ExitWindow>();
        services.AddSingleton<Func<ParentModeWindow>>(provider =>
            () => provider.GetRequiredService<ParentModeWindow>());
        services.AddSingleton<Func<ExitWindow>>(provider =>
            () => provider.GetRequiredService<ExitWindow>());
    }

    /// <summary>
    /// Runs <c>--watchdog</c>, <c>--watchdog-stop</c>,
    /// <c>--uninstall-watchdog</c> and <c>--prepare-data-directory</c> before
    /// the app mutex, onboarding or any window exists. The minimal provider
    /// only needs settings, audit, the runtime folder and the policy.
    /// </summary>
    private async Task RunWatchdogCommandAsync(WatchdogCommandLine command)
    {
        var exitCode = 0;
        ServiceProvider? provider = null;
        IDisposable? correlationScope = null;

        try
        {
            provider = command.Mode == WatchdogCommandMode.Watchdog
                ? BuildWatchdogServiceProvider()
                : BuildMaintenanceServiceProvider();

            correlationScope = provider
                .GetRequiredService<ICorrelationContext>()
                .BeginScope(Guid.NewGuid());

            var logger = provider.GetRequiredService<IAppLogger>();
            logger.Info(LogCategories.Watchdog, $"Watchdog command '{command.Mode}' starting.");

            exitCode = command.Mode switch
            {
                WatchdogCommandMode.Watchdog => await RunWatchdogLoopAsync(provider, command.LoginStart),
                WatchdogCommandMode.Stop => await StopWatchdogAsync(provider, command.WaitTimeout),
                WatchdogCommandMode.Uninstall => await UninstallWatchdogAsync(
                    provider,
                    command.WaitTimeout,
                    command.DeleteUserData),
                WatchdogCommandMode.PrepareDataDirectory => PrepareDataDirectory(provider),
                WatchdogCommandMode.InstallerShutdown => await SignalInstallerShutdownAsync(
                    provider,
                    command.WaitTimeout),
                _ => 0
            };

            logger.Info(LogCategories.Watchdog, $"Watchdog command '{command.Mode}' finished (exit={exitCode}).");
        }
        catch (Exception ex)
        {
            exitCode = 1;

            try
            {
                provider?.GetService<IAppLogger>()?.Error(
                    LogCategories.Watchdog,
                    $"Watchdog command '{command.Mode}' failed.",
                    ex);
            }
            catch
            {
                // Logging a failed command is best effort.
            }
        }
        finally
        {
            correlationScope?.Dispose();

            if (provider is not null)
            {
                try
                {
                    await provider.DisposeAsync();
                }
                catch
                {
                    // A failed provider must not block process exit.
                }
            }

            Shutdown(exitCode);
        }
    }

    private static async Task<int> RunWatchdogLoopAsync(ServiceProvider provider, bool loginStart)
    {
        var logger = provider.GetRequiredService<IAppLogger>();

        try
        {
            // The watchdog can start before the app after an upgrade; applying
            // the schema here lets it read settings instead of failing on an
            // old database.
            await provider.GetRequiredService<SqliteDatabaseInitializer>().InitializeAsync();
        }
        catch (Exception ex)
        {
            logger.Error(
                LogCategories.Watchdog,
                "The watchdog could not prepare the database; it exits and the health task retries.",
                ex);
            return 1;
        }

        logger.Info(LogCategories.Watchdog, "====== EduFocus watchdog started ======");
        await provider.GetRequiredService<WatchdogHost>().RunAsync(loginStart);
        logger.Info(LogCategories.Watchdog, "====== EduFocus watchdog exited ======");
        return 0;
    }

    private static async Task<int> StopWatchdogAsync(ServiceProvider provider, TimeSpan waitTimeout)
    {
        var logger = provider.GetRequiredService<IAppLogger>();
        var stopped = await provider.GetRequiredService<IWatchdogRuntimePort>().RequestStopAsync(waitTimeout);

        if (stopped)
            logger.Info(LogCategories.Watchdog, "Watchdog stopped.");
        else
            logger.Warning(LogCategories.Watchdog, "Watchdog did not stop within the wait time.");

        return stopped ? 0 : 1;
    }

    /// <summary>
    /// Removes scheduled tasks, stops the watchdog, clears the runtime folder,
    /// restores the hosts file and — only when explicitly requested — deletes
    /// the user data directory. Every step is best effort so a failure never
    /// blocks the uninstall, but the exit code reports partial cleanup.
    /// </summary>
    private static async Task<int> UninstallWatchdogAsync(
        ServiceProvider provider,
        TimeSpan waitTimeout,
        bool deleteUserData)
    {
        var logger = provider.GetRequiredService<IAppLogger>();
        var exitCode = 0;

        try
        {
            await provider
                .GetRequiredService<IWatchdogAutoStartPort>()
                .SynchronizeAsync(WatchdogRegistrationMode.None);
        }
        catch (Exception ex)
        {
            exitCode = 1;
            logger.Error(LogCategories.Watchdog, "Uninstall could not unregister watchdog scheduled tasks cleanly.", ex);
            ForceDeleteWatchdogTasksBestEffort();
        }

        var stopped = false;
        try
        {
            stopped = await provider.GetRequiredService<IWatchdogRuntimePort>().RequestStopAsync(waitTimeout);
        }
        catch (Exception ex)
        {
            logger.Warning(LogCategories.Watchdog, $"Graceful watchdog stop threw {ex.GetType().Name}.");
        }

        // Signal any running tray/UI instance via the Administrators/SYSTEM-only
        // shutdown event and give it a brief window to run App.OnExit cleanly
        // before falling back to Process.Kill (#226).
        SignalAndWaitForUiExitBestEffort(TimeSpan.FromSeconds(3));

        // Always sweep residual EduFocus processes even if RequestStopAsync returned true,
        // because a newly spawned process may not yet own Global\EduFocus_Watchdog_Mutex
        // while still holding edufocus.db open during DELETEUSERDATA=1 uninstall (#166).
        var allTerminated = ForceTerminateOtherEduFocusProcesses(logger);
        if (!allTerminated)
        {
            stopped = false;
            exitCode = 1;
            logger.Warning(
                LogCategories.Watchdog,
                "One or more EduFocus processes did not stop within the wait time during uninstall.");
        }
        else
        {
            stopped = true;
        }

        var runtimeFiles = provider.GetRequiredService<WatchdogRuntimeFiles>();
        runtimeFiles.DeleteAll();
        exitCode |= TryDeleteDirectory(runtimeFiles.DirectoryPath, "runtime", logger);

        try
        {
            var recovery = await provider.GetRequiredService<IHostsFileBlocker>().SelfHealAsync();
            if (recovery.Performed)
                logger.Info(LogCategories.Protection, "Uninstall removed the EduFocus section from the hosts file.");
        }
        catch (Exception ex)
        {
            exitCode = 1;
            logger.Error(LogCategories.Protection, "Uninstall could not restore the hosts file.", ex);
        }

        try
        {
            var warnings = await provider.GetRequiredService<IBrowserDnsPolicyPort>().RestoreAsync();
            if (warnings.Count > 0)
                exitCode = 1;
            else
                logger.Info(LogCategories.Protection, "Uninstall restored the browser Secure DNS policy.");
        }
        catch (Exception ex)
        {
            exitCode = 1;
            logger.Error(LogCategories.Protection, "Uninstall could not restore the browser Secure DNS policy.", ex);
        }

        try
        {
            var trust = await provider.GetRequiredService<ILocalCertificateAuthority>().RemoveTrustAsync();
            if (!trust.Ready)
                exitCode = 1;
            else
                logger.Info(
                    LogCategories.Protection,
                    "Uninstall removed the local block-page root certificate from the machine trust store.");
        }
        catch (Exception ex)
        {
            exitCode = 1;
            logger.Error(
                LogCategories.Protection,
                "Uninstall could not remove the local block-page root certificate.",
                ex);
        }

        exitCode |= TryDeleteDirectory(
            provider.GetRequiredService<CertificateAuthorityOptions>().Directory,
            "certificates",
            logger);

        exitCode |= TryDeleteDirectory(
            provider.GetRequiredService<EduFocus.Infrastructure.Protection.HostsFileOptions>().BackupDirectory,
            "hosts backup",
            logger);

        if (deleteUserData && !stopped)
        {
            logger.Error(
                LogCategories.Database,
                "User data was kept because the watchdog did not stop in time during uninstall.");
            return 1;
        }

        if (deleteUserData)
            exitCode |= DeleteUserDataDirectory(logger);

        logger.Info(
            LogCategories.Watchdog,
            deleteUserData
                ? "Watchdog uninstalled and the EduFocus data directory was deleted as requested."
                : "Watchdog uninstalled: scheduled tasks removed, process stopped, runtime files and hosts backup cleared. User data kept.");

        return exitCode;
    }

    private static void ForceDeleteWatchdogTasksBestEffort()
    {
        var schtasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        foreach (var taskName in new[] { WatchdogNames.LogonTaskName, WatchdogNames.HealthTaskName })
        {
            try
            {
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = schtasks,
                    Arguments = $"/Delete /TN \"{taskName}\" /F",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                });
                process?.WaitForExit(3_000);
            }
            catch
            {
            }
        }
    }

    private static bool ForceTerminateOtherEduFocusProcesses(IAppLogger logger)
    {
        var selfPid = Environment.ProcessId;
        var allStopped = true;

        foreach (var name in new[] { "EduFocus", "EduFocus.WPF" })
        {
            System.Diagnostics.Process[] processes;
            try
            {
                processes = System.Diagnostics.Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            foreach (var proc in processes)
            {
                using (proc)
                {
                    if (proc.Id == selfPid)
                    {
                        continue;
                    }

                    try
                    {
                        proc.Kill(entireProcessTree: true);
                        if (!proc.WaitForExit(3_000))
                        {
                            allStopped = false;
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // Process already exited.
                    }
                    catch (Exception ex)
                    {
                        allStopped = false;
                        logger.Warning(
                            LogCategories.Watchdog,
                            $"Could not terminate residual EduFocus process {proc.Id} ({ex.GetType().Name}).");
                    }
                }
            }
        }

        return allStopped;
    }

    /// <summary>
    /// Installer step that creates <c>%ProgramData%\EduFocus</c> with the
    /// Administrators/SYSTEM-only ACL before the first database is written.
    /// </summary>
    private static int PrepareDataDirectory(ServiceProvider provider)
    {
        var logger = provider.GetRequiredService<IAppLogger>();
        var directory = DataDirectorySecurity.EnsureSecure(EduFocusDatabaseOptions.DefaultDirectory);

        logger.Info(
            LogCategories.Database,
            $"Installer prepared the data directory with the restricted ACL: '{directory}'.");
        return 0;
    }

    private static int DeleteUserDataDirectory(IAppLogger logger)
    {
        var directory = Path.GetFullPath(EduFocusDatabaseOptions.DefaultDirectory);
        var programData = Path.GetFullPath(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

        var isExpected =
            string.Equals(Path.GetFileName(directory), "EduFocus", StringComparison.OrdinalIgnoreCase)
            && string.Equals(
                Path.GetDirectoryName(directory)?.TrimEnd(Path.DirectorySeparatorChar),
                programData.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);

        if (!isExpected)
        {
            logger.Error(
                LogCategories.Database,
                $"Refusing to delete '{directory}' because it is not the EduFocus data directory.");
            return 1;
        }

        try
        {
            if (!Directory.Exists(directory))
                return 0;

            Directory.Delete(directory, recursive: true);
            logger.Info(
                LogCategories.Database,
                $"User data deleted from '{directory}' as requested during uninstall.");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.Error(
                LogCategories.Database,
                $"Uninstall could not delete the user data directory '{directory}'.",
                ex);
            return 1;
        }
    }

    private static int TryDeleteDirectory(string directory, string label, IAppLogger logger)
    {
        try
        {
            if (!Directory.Exists(directory))
                return 0;

            var dataRoot = Path.GetFullPath(EduFocusDatabaseOptions.DefaultDirectory)
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(dataRoot, StringComparison.OrdinalIgnoreCase))
            {
                logger.Warning(
                    LogCategories.Database,
                    $"Refusing to delete the {label} folder outside the EduFocus data directory.");
                return 1;
            }

            Directory.Delete(fullPath.TrimEnd(Path.DirectorySeparatorChar), recursive: true);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.Warning(
                LogCategories.Database,
                $"Uninstall could not delete the {label} folder ({ex.GetType().Name}).");
            return 1;
        }
    }

    private static ServiceProvider BuildWatchdogServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddInfrastructureServices();
        services.AddSingleton(new ProtectionHostModeOptions
        {
            ServiceManaged = ServiceInstallationProbe.IsServiceManaged()
        });
        services.AddSingleton(new EduFocusDatabaseOptions
        {
            ProtectDataDirectory = Environment.IsPrivilegedProcess
        });
        services.AddSingleton<IDatabaseKeyStore, DatabaseKeyStore>();
        services.AddSingleton<SqliteDbContextFactory>();
        services.AddSingleton<SqliteDatabaseInitializer>();
        services.AddSingleton<IAppSettingsRepository, SqliteAppSettingsRepository>();
        services.AddSingleton<IAuditLogRepository, SqliteAuditLogRepository>();
        services.AddSingleton(new WatchdogOptions());
        services.AddSingleton<IWatchdogUseCase, WatchdogService>();
        services.AddSingleton<WatchdogHost>();
        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildMaintenanceServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddInfrastructureServices();
        services.AddSingleton(new FileLoggerOptions
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), "EduFocus", "maintenance-logs"),
        });
        return services.BuildServiceProvider();
    }

    private void StartInteractiveUiSessionBeacon()
    {
        _isConsoleSessionActive = WindowsProcessIdentity.IsCurrentProcessInActiveConsoleSession();

        try
        {
            _uiSessionBeacon = new System.Threading.EventWaitHandle(
                initialState: _isConsoleSessionActive,
                mode: System.Threading.EventResetMode.ManualReset,
                name: WatchdogNames.GlobalUiSessionEvent);
        }
        catch
        {
            _uiSessionBeacon = null;
        }

        try
        {
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSystemSessionSwitch;
            _sessionSwitchSubscribed = true;
        }
        catch
        {
            _sessionSwitchSubscribed = false;
        }
    }

    private void OnSystemSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        var nextActive = e.Reason switch
        {
            Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect => false,
            Microsoft.Win32.SessionSwitchReason.RemoteDisconnect => false,
            Microsoft.Win32.SessionSwitchReason.ConsoleConnect => true,
            Microsoft.Win32.SessionSwitchReason.RemoteConnect => true,
            _ => WindowsProcessIdentity.IsCurrentProcessInActiveConsoleSession(),
        };

        _isConsoleSessionActive = nextActive;
        try
        {
            if (nextActive)
                _uiSessionBeacon?.Set();
            else
                _uiSessionBeacon?.Reset();
        }
        catch
        {
        }

        try
        {
            Services?.GetService<CloudCommandWorker>()?.RefreshPollFilterIfChanged();
        }
        catch
        {
        }
    }

    private static void TryRegisterForRestartManager()
    {
        try
        {
            // Opt into Windows Restart Manager WM_QUERYENDSESSION / WM_ENDSESSION
            // notifications during MSI upgrades/uninstalls even when MainWindow is
            // hidden in the system tray (#226).
            _ = RegisterApplicationRestart(null, RestartNoCrash | RestartNoHang);
        }
        catch
        {
            // Best effort on older/restricted hosts.
        }
    }

    private void OnInstallerShutdownSignaled()
    {
        try
        {
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    Services?.GetService<IWatchdogRuntimePort>()?.NotifyCleanExit();
                }
                catch { }

                try
                {
                    Services?.GetService<AppExitState>()?.ApproveExit();
                }
                catch { }

                Shutdown();
            });
        }
        catch
        {
            // Dispatcher may already be shutting down.
        }
    }

    private static async Task<int> SignalInstallerShutdownAsync(
        ServiceProvider provider,
        TimeSpan waitTimeout)
    {
        var logger = provider.GetRequiredService<IAppLogger>();
        var exitCode = 0;

        try
        {
            _ = await provider.GetRequiredService<IWatchdogRuntimePort>().RequestStopAsync(waitTimeout);
        }
        catch (Exception ex)
        {
            logger.Warning(LogCategories.Watchdog, $"Installer watchdog stop threw {ex.GetType().Name}.");
        }

        var cleanlyExited = SignalAndWaitForUiExitBestEffort(waitTimeout);
        if (!cleanlyExited)
        {
            exitCode = 1;
            logger.Warning(LogCategories.App, "EduFocus UI process did not exit within the installer shutdown window.");
        }
        else
        {
            logger.Info(LogCategories.App, "Installer shutdown signal completed cleanly.");
        }

        return exitCode;
    }

    private static bool SignalAndWaitForUiExitBestEffort(TimeSpan timeout)
    {
        try
        {
            _ = InstallerShutdownSignal.TrySignal();
        }
        catch
        {
            // Non-elevated callers cannot signal; elevated MSI deferred actions run as SYSTEM.
        }

        var selfPid = Environment.ProcessId;
        var deadline = DateTime.UtcNow + (timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(3));
        while (DateTime.UtcNow < deadline)
        {
            if (!AnyOtherEduFocusProcessRunning(selfPid))
                return true;

            System.Threading.Thread.Sleep(100);
        }

        return !AnyOtherEduFocusProcessRunning(selfPid);
    }

    private static bool AnyOtherEduFocusProcessRunning(int selfPid)
    {
        foreach (var name in new[] { "EduFocus", "EduFocus.WPF" })
        {
            System.Diagnostics.Process[] processes;
            try
            {
                processes = System.Diagnostics.Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            var anyAlive = false;
            foreach (var proc in processes)
            {
                using (proc)
                {
                    if (proc.Id == selfPid)
                        continue;

                    try
                    {
                        if (!proc.HasExited)
                            anyAlive = true;
                    }
                    catch
                    {
                        anyAlive = true;
                    }
                }
            }

            if (anyAlive)
                return true;
        }

        return false;
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        var logger = Services?.GetService<IAppLogger>();

        try
        {
            Services?.GetService<AppExitState>()?.ApproveExit();
        }
        catch { }

        try
        {
            // Tell the supervisor first: it must not restart the app while
            // Windows is shutting down or signing out.
            Services?.GetService<IWatchdogRuntimePort>()?.NotifySessionEnding();
        }
        catch (Exception ex)
        {
            logger?.Error(LogCategories.Watchdog, "Notifying the watchdog about the Windows shutdown failed.", ex);
        }

        try
        {
            // Best effort with a bounded wait so Windows is never blocked; a
            // cancelled write is healed by ReconcileAsync at the next startup.
            if (Services?.GetService<IAppLifecycleUseCase>() is { } lifecycle)
            {
                var recording = Task.Run(() => lifecycle.NotifySystemShutdownAsync());
                if (!recording.Wait(TimeSpan.FromSeconds(2)))
                    logger?.Warning(LogCategories.App, "Windows shutdown recording timed out.");
            }
        }
        catch (Exception ex)
        {
            logger?.Error(LogCategories.App, "Windows shutdown recording failed.", ex);
        }

        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.GetService<IAppLogger>()?.Info(LogCategories.App, "====== EduFocus exited ======");
        }
        catch { /* best effort */ }

        try
        {
            // The engine and the heartbeat only implement IAsyncDisposable, so
            // the synchronous ServiceProvider.Dispose() would throw.
            if (Services is { } services)
            {
                // Dispose the WPF MediaPlayer and WinForms TrayIconService on the UI thread
                // before waiting on async container disposal so thread-affine handles never deadlock or leak.
                try
                {
                    if (_startupCompleted)
                        services.GetService<IFocusAudioPort>()?.Dispose();
                    if (_trayStarted)
                        services.GetService<TrayIconService>()?.Dispose();
                }
                catch { }

                if (_startupCompleted && services.GetService<CloudCommandWorker>() is { } commandWorker)
                {
                    try
                    {
                        Task.Run(() => commandWorker.StopAsync(TimeSpan.FromSeconds(2)))
                            .Wait(TimeSpan.FromSeconds(3));
                    }
                    catch { /* best effort remote command worker stop before final outbox drain */ }
                }

                if (_startupCompleted && services.GetService<CloudSyncWorker>() is { } syncWorker)
                {
                    try
                    {
                        Task.Run(() => syncWorker.FlushAndStopAsync(TimeSpan.FromSeconds(2)))
                            .Wait(TimeSpan.FromSeconds(3));
                    }
                    catch { /* best effort final outbox drain */ }
                }

                Task.Run(() => services.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception ex)
        {
            try
            {
                Services?.GetService<IAppLogger>()?.Error(LogCategories.App, "Service disposal failed on exit.", ex);
            }
            catch { }
        }
        finally
        {
            if (_sessionSwitchSubscribed)
            {
                try
                {
                    Microsoft.Win32.SystemEvents.SessionSwitch -= OnSystemSessionSwitch;
                }
                catch { }
                _sessionSwitchSubscribed = false;
            }

            if (_uiSessionBeacon is not null)
            {
                try
                {
                    _uiSessionBeacon.Reset();
                    _uiSessionBeacon.Dispose();
                }
                catch { }
                _uiSessionBeacon = null;
            }

            _installerShutdownListener?.Dispose();
            _installerShutdownListener = null;
            _correlationScope?.Dispose();
        }

        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            _ownsMutex = false;
        }

        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static readonly TimeSpan DispatcherStormWindow = TimeSpan.FromSeconds(2);
    private const int MaxRecoverableDispatcherErrorsPerWindow = 5;
    private DateTimeOffset _dispatcherErrorWindowStartUtc;
    private int _dispatcherErrorsInWindow;
    private bool _showingDispatcherErrorDialog;

    public static bool IsFatalDispatcherException(Exception? exception)
    {
        var visited = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<Exception>();
        if (exception is not null)
            stack.Push(exception);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!visited.Add(current))
                continue;

            if (current is OutOfMemoryException
                or StackOverflowException
                or AccessViolationException
                or System.Runtime.InteropServices.SEHException
                or BadImageFormatException
                or InvalidProgramException)
            {
                return true;
            }

            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    if (inner is not null)
                        stack.Push(inner);
                }
            }
            else if (current.InnerException is not null)
            {
                stack.Push(current.InnerException);
            }
        }

        return false;
    }

    private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Services?.GetService<IAppLogger>()?.Error(LogCategories.UI, "Unhandled Dispatcher exception caught.", e.Exception);
        }
        catch { }

        // Never mask corrupted-process / fatal CLR exceptions (#178).
        if (IsFatalDispatcherException(e.Exception))
        {
            e.Handled = false;
            return;
        }

        if (!_startupCompleted)
        {
            e.Handled = true;
            try
            {
                MessageBox.Show(
                    "Không thể hoàn tất khởi động giao diện EduFocus. Chi tiết lỗi đã được ghi vào nhật ký ứng dụng.",
                    "Lỗi khởi động EduFocus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch { }

            try
            {
                Shutdown(1);
            }
            catch { }
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (now - _dispatcherErrorWindowStartUtc > DispatcherStormWindow)
        {
            _dispatcherErrorWindowStartUtc = now;
            _dispatcherErrorsInWindow = 0;
        }

        _dispatcherErrorsInWindow++;
        if (_dispatcherErrorsInWindow > MaxRecoverableDispatcherErrorsPerWindow)
        {
            // Break out of continuous render/layout exception storms instead of spinning forever.
            e.Handled = false;
            return;
        }

        e.Handled = true;
        if (!_showingDispatcherErrorDialog && _dispatcherErrorsInWindow == 1)
        {
            _showingDispatcherErrorDialog = true;
            try
            {
                MessageBox.Show(
                    "Giao diện vừa gặp lỗi không mong muốn. Trạng thái bảo vệ nền vẫn được giữ nguyên và chi tiết đã được ghi vào nhật ký.",
                    "Cảnh báo giao diện EduFocus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch { }
            finally
            {
                _showingDispatcherErrorDialog = false;
            }
        }
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        try
        {
            if (e.ExceptionObject is Exception exception)
                Services?.GetService<IAppLogger>()?.Error(LogCategories.App, "Unhandled background domain exception caught.", exception);
        }
        catch { }
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e)
    {
        try
        {
            Services?.GetService<IAppLogger>()?.Error(LogCategories.UI, "Unobserved task exception caught.", e.Exception);
        }
        catch { }
        e.SetObserved();
    }
}
