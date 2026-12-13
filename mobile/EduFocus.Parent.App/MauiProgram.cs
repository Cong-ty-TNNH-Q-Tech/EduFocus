using System.Reflection;
using CommunityToolkit.Maui;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.App.ViewModels;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Core.Snapshots;
using ZXing.Net.Maui.Controls;

namespace EduFocus.Parent.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseBarcodeReader();

        builder.Services.AddSingleton<AppState>();
        builder.Services.AddSingleton<ITokenStore, SecureStorageTokenStore>();
        builder.Services.AddSingleton<IKeyValueStore, PreferencesKeyValueStore>();
        builder.Services.AddSingleton<ParentSettingsStore>();
        builder.Services.AddHttpClient(CloudApiClient.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EduFocusParent/0.1");
        });
        builder.Services.AddSingleton<ICloudApiClient, CloudApiClient>();
        builder.Services.AddSingleton<ParentDataCache>();
        builder.Services.AddSingleton<SessionExpiryService>();
        builder.Services.AddSingleton<IPairingService>(sp => new PairingService(
            sp.GetRequiredService<ICloudApiClient>(),
            sp.GetRequiredService<ITokenStore>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<ParentSettingsStore>(),
            sp.GetRequiredService<ParentDataCache>(),
            BuildConfig.AllowInsecureCloudEndpoints,
            sp.GetRequiredService<SessionExpiryService>()));
        builder.Services.AddSingleton<LinkStateRestorer>();
        builder.Services.AddSingleton<PairingViewModel>();
        builder.Services.AddSingleton<IBillingService, BillingService>();
        builder.Services.AddSingleton(sp => new SubscriptionStateStore(
            sp.GetRequiredService<IBillingService>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<PushEventHub>()));
        builder.Services.AddSingleton(sp => new SubscriptionPaywallViewModel(
            sp.GetRequiredService<IBillingService>(),
            sp.GetRequiredService<SubscriptionStateStore>(),
            sp.GetRequiredService<IPairingService>(),
            sp.GetRequiredService<IFamilyAdminService>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            uiDispatcher: static action =>
            {
                if (MainThread.IsMainThread)
                    action();
                else
                    MainThread.BeginInvokeOnMainThread(action);
            }));
        builder.Services.AddSingleton<SettingsViewModel>();
        builder.Services.AddSingleton<ISnapshotKeyStore, Platforms.Android.AndroidSnapshotKeyStore>();
        builder.Services.AddSingleton<ILiveSnapshotAuthService, AndroidLiveSnapshotAuthService>();
        builder.Services.AddSingleton<ILiveSnapshotService>(sp => new LiveSnapshotService(
            sp.GetRequiredService<ICloudApiClient>(),
            sp.GetRequiredService<ISnapshotKeyStore>(),
            sp.GetRequiredService<ILiveSnapshotAuthService>(),
            sp.GetRequiredService<SubscriptionStateStore>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            sp.GetRequiredService<PushEventHub>()));
        builder.Services.AddSingleton<LiveSnapshotViewModel>();
        builder.Services.AddSingleton<IParentDataService, ParentDataService>();
        builder.Services.AddSingleton<IFamilyAdminService, FamilyAdminService>();
        builder.Services.AddSingleton(sp => new NotificationBadgeService(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentDataCache>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<ParentSettingsStore>(),
            sp.GetRequiredService<PushEventHub>(),
            uiDispatcher: static action =>
            {
                if (MainThread.IsMainThread)
                    action();
                else
                    MainThread.BeginInvokeOnMainThread(action);
            }));
        builder.Services.AddSingleton<IRemoteProtectionAuthService, AndroidRemoteProtectionAuthService>();
        builder.Services.AddSingleton(sp => new OverviewViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentDataCache>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            badgeService: sp.GetRequiredService<NotificationBadgeService>()));
        builder.Services.AddSingleton(sp => new RemoteControlViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentDataCache>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            protectionAuth: sp.GetRequiredService<IRemoteProtectionAuthService>(),
            familyAdmin: sp.GetRequiredService<IFamilyAdminService>(),
            settings: sp.GetRequiredService<ParentSettingsStore>()));
        builder.Services.AddSingleton(sp => new ReportsViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentDataCache>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>()));
        builder.Services.AddSingleton(sp => new NotificationsViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentDataCache>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            sp.GetRequiredService<NotificationBadgeService>()));
        builder.Services.AddSingleton(sp => new NotificationPreferencesViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>(),
            sp.GetRequiredService<ParentSettingsStore>()));
        builder.Services.AddSingleton(sp => new QuietHoursOnboardingViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<ParentSettingsStore>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>()));
        builder.Services.AddTransient(sp => new SessionReportViewModel(
            sp.GetRequiredService<IParentDataService>(),
            sp.GetRequiredService<AppState>(),
            sp.GetRequiredService<SessionExpiryService>()));

        builder.Services.AddSingleton<PushNotificationDedupe>();
        builder.Services.AddSingleton<PushEventHub>();
        builder.Services.AddSingleton<IPushConfigService, PushConfigService>();
        builder.Services.AddSingleton<IPushRegistrationService, PushRegistrationService>();
        builder.Services.AddSingleton<IPushStreamClient, PushStreamClient>();
        builder.Services.AddSingleton<PushNotificationPresenter>();
        builder.Services.AddSingleton<PushPermissionService>();
        builder.Services.AddSingleton<UnifiedPushManager>();
        builder.Services.AddSingleton<PushCoordinator>();
        builder.Services.AddSingleton<PushMessageHandler>();

        return builder.Build();
    }
}

internal static class BuildConfig
{
#if DEBUG
    public const bool AllowInsecureCloudEndpoints = true;
#else
    public const bool AllowInsecureCloudEndpoints = false;
#endif

    public static string CloudRelayBaseUrl =>
        typeof(BuildConfig).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute =>
                string.Equals(attribute.Key, "CloudRelayBaseUrl", StringComparison.Ordinal))
            ?.Value
            ?.Trim()
        ?? string.Empty;
}
