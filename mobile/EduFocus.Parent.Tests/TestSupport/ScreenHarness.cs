using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Tests.TestSupport;

internal sealed class ScreenHarness
{
    public static readonly DateTimeOffset Now = new(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 11, 17);

    public ScreenHarness()
    {
        State = new AppState
        {
            CloudBaseUrl = "https://cloud.example.com",
            IsLinked = true,
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.NewGuid(),
            TimeZone = "Asia/Ho_Chi_Minh",
            DesktopName = "Student PC",
        };
        Settings = new ParentSettingsStore(KeyValue)
        {
            FamilyId = State.FamilyId,
            DeviceId = State.DeviceId,
            DesktopName = State.DesktopName,
            TimeZoneId = State.TimeZone,
        };
        Cache = new ParentDataCache(KeyValue, () => Now);
        Session = new SessionExpiryService(Tokens, State, Settings, Cache);
        Badge = new NotificationBadgeService(Api, Cache, State, Settings);
    }

    public FakeKeyValueStore KeyValue { get; } = new();

    public MemoryTokenStore Tokens { get; } = new("efm_token");

    public AppState State { get; }

    public ParentSettingsStore Settings { get; }

    public ParentDataCache Cache { get; }

    public SessionExpiryService Session { get; }

    public FakeParentDataService Api { get; } = new();

    public NotificationBadgeService Badge { get; }

    public FakeRemoteProtectionAuthService ProtectionAuth { get; } = new();

    public List<TimeSpan> Delays { get; } = [];

    public OverviewViewModel Overview(bool withBadge = true) =>
        new(
            Api,
            Cache,
            State,
            Session,
            () => Now,
            withBadge ? Badge : null);

    public RemoteControlViewModel RemoteControl(bool withProtectionAuth = true) =>
        new(
            Api,
            Cache,
            State,
            Session,
            () => Now,
            withProtectionAuth ? ProtectionAuth : null,
            (span, _) =>
            {
                Delays.Add(span);
                return Task.CompletedTask;
            });

    public ReportsViewModel Reports() =>
        new(Api, Cache, State, Session, () => Now);

    public NotificationsViewModel Notifications(bool withBadge = true) =>
        new(Api, Cache, State, Session, withBadge ? Badge : null);

    public NotificationPreferencesViewModel NotificationPreferences() =>
        new(Api, State, Session);

    public QuietHoursOnboardingViewModel QuietHoursOnboarding(TimeZoneInfo? localTimeZone = null) =>
        new(Api, Settings, State, Session, localTimeZone, () => Now);

    public SessionReportViewModel SessionReport() =>
        new(Api, State, Session, () => Now);
}

internal sealed class FakeRemoteProtectionAuthService : IRemoteProtectionAuthService
{
    public bool ConfirmEnableResult { get; set; } = true;

    public bool AuthorizeDisableResult { get; set; } = true;

    public Func<string, Task<bool>>? AuthorizeDisableHandler { get; set; }

    public int ConfirmEnableCalls { get; private set; }

    public int AuthorizeDisableCalls { get; private set; }

    public List<string> SuccessNotifications { get; } = [];

    public Task<bool> ConfirmEnableAsync(
        string desktopName,
        CancellationToken cancellationToken = default)
    {
        ConfirmEnableCalls++;
        return Task.FromResult(ConfirmEnableResult);
    }

    public Task<bool> AuthorizeDisableAsync(
        string desktopName,
        CancellationToken cancellationToken = default)
    {
        AuthorizeDisableCalls++;
        if (AuthorizeDisableHandler is not null)
            return AuthorizeDisableHandler(desktopName);

        return Task.FromResult(AuthorizeDisableResult);
    }

    public Task NotifySuccessAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        SuccessNotifications.Add(message);
        return Task.CompletedTask;
    }
}
