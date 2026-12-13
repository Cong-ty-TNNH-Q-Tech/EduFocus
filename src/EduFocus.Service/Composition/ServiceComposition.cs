using System.Net.Http;
using EduFocus.Domain.Protection;
using EduFocus.Infrastructure;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Infrastructure.Logging;
using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.Service.Cloud;
using EduFocus.Service.Control;
using EduFocus.Service.Hosting;
using EduFocus.Service.NoOps;
using EduFocus.Service.Runtime;
using EduFocus.SqliteDataAccess.Persistence;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.UseCases.Blocking;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Licensing;
using EduFocus.UseCases.Protection;
using EduFocus.UseCases.Retention;
using EduFocus.UseCases.Schedule;
using EduFocus.UseCases.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace EduFocus.Service.Composition;

/// <summary>
/// Service-process composition. It reuses every infrastructure adapter, swaps
/// interactive-only monitoring ports for no-ops, and owns the protection state
/// machine, heartbeat, schedule, retention, and background Cloud Relay command
/// polling / outbox sync (#172). Logs go to ProgramData because SYSTEM has no
/// local-app-data profile.
/// </summary>
public static class ServiceComposition
{
    public static ServiceProvider Build(ServicePowerNotifier powerNotifier)
    {
        ArgumentNullException.ThrowIfNull(powerNotifier);

        var services = new ServiceCollection();

        services.AddInfrastructureServices();
        services.AddSingleton(
            new FileLoggerOptions
            {
                DirectoryPath = Path.Combine(EduFocusDatabaseOptions.DefaultDirectory, "logs")
            });

        services.AddSingleton(new EduFocusDatabaseOptions());
        services.AddSingleton<IDatabaseKeyStore, DatabaseKeyStore>();
        services.AddSingleton<SqliteDbContextFactory>();
        services.AddSingleton<SqliteDatabaseInitializer>();
        services.AddSingleton<IAppSettingsRepository, SqliteAppSettingsRepository>();
        services.AddSingleton<IParentCredentialRepository, SqliteParentCredentialRepository>();
        services.AddSingleton<IAuditLogRepository, SqliteAuditLogRepository>();
        services.AddSingleton<IStudySessionRepository, SqliteStudySessionRepository>();
        services.AddSingleton<IAttentionEventRepository, SqliteAttentionEventRepository>();
        services.AddSingleton<IActivitySampleRepository, SqliteActivitySampleRepository>();
        services.AddSingleton<IScheduleWindowRepository, SqliteScheduleWindowRepository>();
        services.AddSingleton<IBlockRuleRepository, SqliteBlockRuleRepository>();
        services.AddSingleton<IBlockedAttemptRepository, SqliteBlockedAttemptRepository>();
        services.AddSingleton<IRetentionRepository, SqliteRetentionRepository>();
        services.AddSingleton<ICloudLinkRepository, SqliteCloudLinkRepository>();
        services.AddSingleton<ICloudOutboxRepository, SqliteCloudOutboxRepository>();
        services.AddSingleton<ICloudExecutedCommandRepository, SqliteCloudExecutedCommandRepository>();
        services.AddSingleton<ICloudTrustedDeviceRepository, SqliteCloudTrustedDeviceRepository>();
        services.AddSingleton<ILicenseLeaseRepository, SqliteLicenseLeaseRepository>();

        services.AddSingleton<ISystemPowerEventPort>(powerNotifier);
        services.AddSingleton(new StudySessionHeartbeatOptions());
        services.AddSingleton<IStudySessionHeartbeatUseCase, StudySessionHeartbeatService>();
        services.AddSingleton<IActivityUseCase, NullActivityUseCase>();
        services.AddSingleton<IAttentionPipelineUseCase, NullAttentionPipelineUseCase>();
        services.AddSingleton<IAttentionMonitorUseCase, NullAttentionMonitorUseCase>();

        services.AddSingleton(BuiltInRuleCatalog.Default);
        services.AddSingleton<IBlockRuleSeedUseCase, BlockRuleSeedService>();
        services.AddSingleton<ServiceRequestAuthorizer>();
        services.AddSingleton<IParentAuthorizer>(provider => provider.GetRequiredService<ServiceRequestAuthorizer>());
        services.AddSingleton<ServiceRuntimeStatus>();

        // Cloud Relay workers stay completely inert until the parent consents and pairs
        // in Parent Mode; when paired, the Windows Service owns long-poll command reception
        // and outbox delivery even while the WPF UI is closed (#172).
        services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        });
        services.AddSingleton<ICloudSyncPort>(provider => new CloudSyncClient(
            provider.GetRequiredService<HttpClient>(),
            typeof(ServiceComposition).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"));
        services.AddSingleton<ILicenseTokenVerifierPort>(_ =>
            Ed25519LicenseTokenVerifierAdapter.CreateForHost(typeof(ServiceComposition).Assembly));
        services.AddSingleton<ILicenseEntitlementUseCase, LicenseEntitlementService>();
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
            onLinkChanged: () => provider.GetService<IServiceCloudCoordinator>()?.Wake(),
            provider.GetRequiredService<ILicenseLeaseRepository>(),
            provider.GetRequiredService<ILicenseEntitlementUseCase>(),
            provider.GetRequiredService<ICloudTrustedDeviceRepository>()));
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
        services.AddSingleton<ICloudOutboxUseCase, CloudOutboxService>();
        services.AddSingleton<ICloudEventSink, CloudEventSink>();
        services.AddSingleton<CloudDailySummaryProducer>();
        services.AddSingleton<CloudProtectionStateProducer>();
        services.AddSingleton<CloudSessionActivityReportProducer>();
        services.AddSingleton<CloudSecurityAlertProducer>();
        services.AddSingleton<CloudBlockedAttemptProducer>();

        services.AddSingleton<ProtectionService>();
        services.AddSingleton<IProtectionUseCase>(provider =>
            new CloudEventProtectionDecorator(
                provider.GetRequiredService<ProtectionService>(),
                provider.GetRequiredService<CloudDailySummaryProducer>(),
                provider.GetRequiredService<ICloudEventSink>(),
                provider.GetRequiredService<IAppLogger>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<CloudSessionActivityReportProducer>(),
                provider.GetRequiredService<IStudySessionRepository>(),
                provider.GetRequiredService<CloudProtectionStateProducer>(),
                provider.GetRequiredService<IParentAuthorizer>()));

        services.AddSingleton(provider =>
        {
            var runtimeStatus = provider.GetRequiredService<ServiceRuntimeStatus>();
            var timeProvider = provider.GetRequiredService<TimeProvider>();
            return new CloudCommandWorker(
                provider.GetRequiredService<ICloudLinkRepository>(),
                provider.GetRequiredService<ICloudExecutedCommandRepository>(),
                provider.GetRequiredService<ICloudSyncPort>(),
                provider.GetRequiredService<IProtectionUseCase>(),
                provider.GetRequiredService<IParentAuthorizer>(),
                provider.GetRequiredService<IMonotonicClockPort>(),
                provider.GetRequiredService<IAuditLogRepository>(),
                provider.GetRequiredService<ICorrelationContext>(),
                provider.GetRequiredService<IAppLogger>(),
                timeProvider,
                onRemoteCommandExecuted: (commandId, result, enabled) =>
                {
                    var (health, reason) = ServiceRuntimeStatus.EvaluateOperation(result);
                    runtimeStatus.UpdateHealth(health, reason);
                    runtimeStatus.RecordRemoteCommand(commandId, enabled, timeProvider.GetUtcNow());
                },
                pollFilter: CloudCommandPollFilter.ProtectionOnly,
                pollFilterResolver: InteractiveUiSessionDetector.ResolveServicePollFilter);
        });
        services.AddSingleton<IServiceCloudCoordinator, ServiceCloudCoordinator>();

        services.AddSingleton<IScheduleUseCase, ScheduleService>();
        services.AddSingleton(new RetentionOptions());
        services.AddSingleton<IRetentionUseCase, RetentionService>();

        services.AddSingleton(new ServiceRuntimeOptions());
        services.AddSingleton(new ServiceControlServerOptions
        {
            ExpectedClientImagePath = Path.Combine(
                AppContext.BaseDirectory,
                ServiceIdentity.UiExecutableName),
            AllowCurrentUser = !Environment.UserInteractive ? false : true
        });
        services.AddSingleton<IPipeClientVerifier>(provider =>
        {
            var options = provider.GetRequiredService<ServiceControlServerOptions>();
            var diagnosticImagePath = Path.Combine(
                AppContext.BaseDirectory,
                ServiceIdentity.ServiceExecutableName);
            return new ExpectedProcessPipeClientVerifier(options.ExpectedClientImagePath!, diagnosticImagePath);
        });
        services.AddSingleton<IServiceControlHandler>(provider => new ServiceCommandHandler(
            provider.GetRequiredService<IProtectionUseCase>(),
            provider.GetRequiredService<ServiceRequestAuthorizer>(),
            provider.GetRequiredService<ServiceRuntimeStatus>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IAppLogger>(),
            wakeCloud: () => provider.GetService<IServiceCloudCoordinator>()?.Wake(),
            onClientActivity: () => provider.GetService<CloudCommandWorker>()?.RefreshPollFilterIfChanged()));
        services.AddSingleton<ServiceControlServer>();
        services.AddSingleton<ServiceRuntime>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = false,
            ValidateScopes = false
        });
    }
}
