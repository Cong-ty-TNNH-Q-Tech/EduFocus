using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Tracks unread notification count locally against <see cref="ParentSettingsStore.NotificationsLastSeenUtc"/>
/// using the server's <see cref="NotificationDto.CreatedAtUtc"/> high-water mark so phone/server clock skew
/// never causes permanently unread or missed badges.
/// </summary>
public sealed partial class NotificationBadgeService : ObservableObject, IDisposable
{
    private readonly IParentDataService data;
    private readonly ParentDataCache cache;
    private readonly AppState appState;
    private readonly ParentSettingsStore settings;
    private readonly PushEventHub? _pushEvents;
    private bool _disposed;

    public NotificationBadgeService(
        IParentDataService data,
        ParentDataCache cache,
        AppState appState,
        ParentSettingsStore settings,
        PushEventHub? pushEvents = null)
    {
        this.data = data;
        this.cache = cache;
        this.appState = appState;
        this.settings = settings;
        _pushEvents = pushEvents;

        if (_pushEvents is not null)
        {
            _pushEvents.Received += OnPushReceived;
        }
    }

    [ObservableProperty] private int _unreadCount;
    [ObservableProperty] private bool _hasMoreThanFirstPage;

    public bool HasUnread => UnreadCount > 0;

    public string BadgeText =>
        UnreadCount <= 0
            ? string.Empty
            : HasMoreThanFirstPage
                ? $"{NotificationsViewModel.PageSize}+"
                : UnreadCount.ToString(CultureInfo.InvariantCulture);

    partial void OnUnreadCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(BadgeText));
    }

    partial void OnHasMoreThanFirstPageChanged(bool value) =>
        OnPropertyChanged(nameof(BadgeText));

    public void MarkFirstPageSeen(IReadOnlyList<NotificationDto> firstPageItems)
    {
        if (firstPageItems.Count > 0)
        {
            var maxCreatedUtc = firstPageItems.Max(n => n.CreatedAtUtc).ToUniversalTime();
            var existing = settings.NotificationsLastSeenUtc;
            settings.NotificationsLastSeenUtc = existing is { } current && current > maxCreatedUtc
                ? current
                : maxCreatedUtc;
        }

        HasMoreThanFirstPage = false;
        UnreadCount = 0;
    }

    public void UpdateFromFirstPage(IReadOnlyList<NotificationDto> firstPageItems, bool hasMorePages)
    {
        if (!appState.IsLinked)
        {
            Reset();
            return;
        }

        var lastSeen = settings.NotificationsLastSeenUtc;
        var count = firstPageItems.Count(n =>
            lastSeen is null || n.CreatedAtUtc.ToUniversalTime() > lastSeen.Value);

        HasMoreThanFirstPage = hasMorePages
            && firstPageItems.Count >= NotificationsViewModel.PageSize
            && count == firstPageItems.Count;
        UnreadCount = count;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!appState.IsLinked || appState.FamilyId is not { } familyId)
        {
            Reset();
            return;
        }

        try
        {
            var page = await data.GetNotificationsAsync(
                NotificationsViewModel.PageSize,
                before: null,
                cancellationToken);

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                if (!appState.IsLinked)
                    Reset();
                return;
            }

            cache.SaveNotifications(page);
            UpdateFromFirstPage(page.Items, page.NextBefore is not null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch
        {
            if (appState.IsLinked
                && appState.FamilyId == familyId
                && cache.TryGetNotifications(out var cachedPage, out _))
            {
                UpdateFromFirstPage(cachedPage.Items, cachedPage.NextBefore is not null);
            }
        }
    }

    public void Reset()
    {
        HasMoreThanFirstPage = false;
        UnreadCount = 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_pushEvents is not null)
        {
            _pushEvents.Received -= OnPushReceived;
        }
    }

    private void OnPushReceived(PushNotificationPayload payload)
    {
        if (!appState.IsLinked
            || payload.Type is PushNotificationType.CommandCompleted or PushNotificationType.SubscriptionUpdated)
        {
            return;
        }

        // Optimistically show an unread indicator immediately even if OverviewPage is within
        // its 15-second AutoReloadCooldown, then reconcile exact count from server.
        if (UnreadCount <= 0)
        {
            UnreadCount = 1;
        }

        _ = RefreshAsync();
    }
}
