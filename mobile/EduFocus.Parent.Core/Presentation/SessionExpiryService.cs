using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Clears the local link when the cloud rejects the token (401) and raises a
/// single event per link generation so the shell can send the user back to the
/// welcome screen without racing against concurrent re-pairing (#169).
/// </summary>
public sealed class SessionExpiryService(
    ITokenStore tokenStore,
    AppState appState,
    ParentSettingsStore settings,
    ParentDataCache cache)
{
    private readonly SemaphoreSlim _mutex = new(1, 1);
    private readonly object _ctsLock = new();
    private CancellationTokenSource? _activeClearCts;
    private long? _expiredGeneration;
    private int _suppressExpiredCount;

    public event Action? Expired;

    public IDisposable SuppressExpiryAlerts()
    {
        Interlocked.Increment(ref _suppressExpiredCount);
        return new SuppressExpiryScope(this);
    }

    public async Task ClearLocalAsync(CancellationToken cancellationToken = default)
    {
        await tokenStore.ClearAsync(cancellationToken);
        appState.CommitUnlinked();
        settings.ClearLink();
        cache.Clear();
    }

    public Task HandleUnauthorizedAsync(CancellationToken cancellationToken = default) =>
        HandleUnauthorizedCoreAsync(expectedGeneration: null, cancellationToken);

    public Task HandleUnauthorizedAsync(
        Exception? exception,
        CancellationToken cancellationToken = default) =>
        HandleUnauthorizedCoreAsync(
            (exception as CloudApiException)?.LinkGeneration,
            cancellationToken);

    public Task HandleUnauthorizedAsync(
        long expectedLinkGeneration,
        CancellationToken cancellationToken = default) =>
        HandleUnauthorizedCoreAsync(expectedLinkGeneration, cancellationToken);

    /// <summary>
    /// Cancels and awaits any in-flight 401 cleanup before advancing
    /// <see cref="AppState.LinkGeneration"/> so a newly claimed pairing can never
    /// be wiped by an earlier session-expiry task (#169).
    /// </summary>
    public Task<long> PrepareForLinkTransitionAsync(CancellationToken cancellationToken = default) =>
        PrepareForLinkTransitionAsync(markTransitioning: false, cancellationToken);

    public async Task<long> PrepareForLinkTransitionAsync(
        bool markTransitioning,
        CancellationToken cancellationToken = default)
    {
        CancelInFlightClear();
        await _mutex.WaitAsync(cancellationToken);
        try
        {
            _expiredGeneration = null;
            return markTransitioning
                ? appState.BeginLinkTransition()
                : appState.AdvanceLinkGeneration();
        }
        finally
        {
            _mutex.Release();
        }
    }

    public void Reset()
    {
        CancelInFlightClear();
        _expiredGeneration = null;
    }

    private async Task HandleUnauthorizedCoreAsync(
        long? expectedGeneration,
        CancellationToken cancellationToken)
    {
        var targetGeneration = expectedGeneration ?? appState.LinkGeneration;

        await _mutex.WaitAsync(cancellationToken);
        var raiseExpired = false;
        CancellationTokenSource? clearCts = null;
        try
        {
            var snapshot = appState.GetLinkSnapshot();
            if (snapshot.IsTransitioning || snapshot.LinkGeneration != targetGeneration)
                return;

            if (_expiredGeneration == targetGeneration)
                return;

            if (!snapshot.IsLinked && expectedGeneration is not null)
                return;

            clearCts = new CancellationTokenSource();
            lock (_ctsLock)
            {
                _activeClearCts = clearCts;
            }

            await ClearLocalAsync(clearCts.Token);
            if (appState.LinkGeneration != targetGeneration || clearCts.IsCancellationRequested)
                return;

            _expiredGeneration = targetGeneration;
            raiseExpired = true;
        }
        catch (OperationCanceledException) when (clearCts?.IsCancellationRequested == true && !cancellationToken.IsCancellationRequested)
        {
            // Cancelled cleanly by PrepareForLinkTransitionAsync / Reset during re-pairing.
            return;
        }
        finally
        {
            if (clearCts is not null)
            {
                lock (_ctsLock)
                {
                    if (ReferenceEquals(_activeClearCts, clearCts))
                        _activeClearCts = null;
                }

                clearCts.Dispose();
            }

            _mutex.Release();
        }

        if (raiseExpired
            && appState.LinkGeneration == targetGeneration
            && Volatile.Read(ref _suppressExpiredCount) == 0)
        {
            Expired?.Invoke();
        }
    }

    private void CancelInFlightClear()
    {
        lock (_ctsLock)
        {
            try
            {
                _activeClearCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private sealed class SuppressExpiryScope(SessionExpiryService owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Interlocked.Decrement(ref owner._suppressExpiredCount);
            }
        }
    }
}
