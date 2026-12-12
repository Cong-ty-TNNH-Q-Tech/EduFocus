using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Notifications;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class NotificationsViewModel(
    IParentDataService data,
    ParentDataCache cache,
    AppState appState,
    SessionExpiryService session,
    NotificationBadgeService? badgeService = null) : ObservableObject
{
    public const int PageSize = 50;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isShowingCachedData;
    [ObservableProperty] private string _cachedBannerText = string.Empty;
    [ObservableProperty] private IReadOnlyList<NotificationItem> _items = [];
    [ObservableProperty] private bool _hasItems;
    [ObservableProperty] private bool _showEmptyState;
    [ObservableProperty] private bool _canLoadMore;
    [ObservableProperty] private bool _isLoadingMore;
    [ObservableProperty] private bool _showPushPermissionHint;

    public bool HasError => ErrorMessage.Length > 0;

    private string? _nextBefore;
    private int _loadGeneration;
    private Guid? _displayedFamilyId;
    private CancellationTokenSource? _activeLoadCts;
    private CancellationTokenSource? _activeLoadMoreCts;
    private List<NotificationItem> _loaded = [];

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    public async Task LoadAsync()
    {
        if ((IsLoading || IsRefreshing) && IsDisplayedFamilyCurrent())
            return;

        await LoadCoreAsync(refresh: false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        // RefreshView sets IsRefreshing before it invokes this command, so a
        // guard on IsRefreshing would swallow every pull-to-refresh and leave
        // the spinner stuck. Only an in-flight full load for the same family blocks a refresh.
        if (IsLoading && IsDisplayedFamilyCurrent())
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(refresh: true);
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (IsLoadingMore
            || IsLoading
            || IsRefreshing
            || _nextBefore is null
            || !appState.IsLinked
            || appState.FamilyId is not { } familyId
            || _displayedFamilyId != familyId)
        {
            return;
        }

        var generation = _loadGeneration;
        var cursor = _nextBefore;
        CancelSafely(_activeLoadMoreCts);
        using var loadMoreCts = new CancellationTokenSource();
        _activeLoadMoreCts = loadMoreCts;

        IsLoadingMore = true;
        ErrorMessage = string.Empty;
        try
        {
            var page = await data.GetNotificationsAsync(PageSize, cursor, loadMoreCts.Token);
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != familyId)
                return;

            _nextBefore = page.NextBefore;
            ApplyPage(page.Items, replace: false);
        }
        catch (OperationCanceledException) when (loadMoreCts.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != familyId)
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            ErrorMessage = CloudErrors.Describe(exception);
        }
        finally
        {
            if (ReferenceEquals(_activeLoadMoreCts, loadMoreCts))
                _activeLoadMoreCts = null;

            if (generation == _loadGeneration && appState.IsLinked && appState.FamilyId == familyId)
            {
                IsLoadingMore = false;
                CanLoadMore = _nextBefore is not null;
            }
            else if (generation == _loadGeneration)
            {
                IsLoadingMore = false;
                CanLoadMore = false;
            }
        }
    }

    private async Task LoadCoreAsync(bool refresh)
    {
        var generation = ++_loadGeneration;
        CancelSafely(_activeLoadMoreCts);
        CancelSafely(_activeLoadCts);
        using var loadCts = new CancellationTokenSource();
        _activeLoadCts = loadCts;
        var effectiveToken = loadCts.Token;

        IsLoadingMore = false;
        if (refresh)
        {
            IsLoading = false;
            IsRefreshing = true;
        }
        else
        {
            IsRefreshing = false;
            IsLoading = true;
        }

        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var familyId = appState.FamilyId;
        ErrorMessage = string.Empty;

        try
        {
            if (!appState.IsLinked)
            {
                _displayedFamilyId = null;
                _nextBefore = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                badgeService?.Reset();
                ApplyPage([], replace: true);
                return;
            }

            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                _nextBefore = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                badgeService?.Reset();
                ApplyPage([], replace: true);
            }

            var page = await data.GetNotificationsAsync(PageSize, before: null, effectiveToken);
            if (generation != _loadGeneration)
                return;

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                _displayedFamilyId = null;
                _nextBefore = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                if (!appState.IsLinked)
                    badgeService?.Reset();
                ApplyPage([], replace: true);
                return;
            }

            cache.SaveNotifications(page);
            _nextBefore = page.NextBefore;
            IsShowingCachedData = false;
            CachedBannerText = string.Empty;
            ApplyPage(page.Items, replace: true);
            badgeService?.MarkFirstPageSeen(page.Items);
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration)
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception);

            if (appState.IsLinked && appState.FamilyId != familyId)
                return;

            ErrorMessage = CloudErrors.Describe(exception);
            if (appState.IsLinked && cache.TryGetNotifications(out var cachedPage, out var savedAt))
            {
                IsShowingCachedData = true;
                CachedBannerText =
                    $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(savedAt, zone)}.";
                _nextBefore = cachedPage.NextBefore;
                ApplyPage(cachedPage.Items, replace: true);
                badgeService?.MarkFirstPageSeen(cachedPage.Items);
            }
            else
            {
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                _nextBefore = null;
                ApplyPage([], replace: true);
            }
        }
        finally
        {
            if (ReferenceEquals(_activeLoadCts, loadCts))
                _activeLoadCts = null;

            if (generation == _loadGeneration)
            {
                IsLoading = false;
                IsRefreshing = false;
            }
        }
    }

    private void ApplyPage(IReadOnlyList<NotificationDto> notifications, bool replace)
    {
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var mapped = notifications.Select(n => new NotificationItem(n, zone)).ToList();
        _loaded = replace ? mapped : [.. _loaded, .. mapped];
        Items = _loaded;
        HasItems = _loaded.Count > 0;
        ShowEmptyState = !HasItems;
        CanLoadMore = _nextBefore is not null;
    }

    private bool IsDisplayedFamilyCurrent() =>
        appState.IsLinked
            ? _displayedFamilyId == appState.FamilyId
            : _displayedFamilyId is null;

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
            return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
