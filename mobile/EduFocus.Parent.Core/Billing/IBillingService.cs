using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Billing;

public interface IBillingService
{
    Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default);

    Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(CancellationToken cancellationToken = default);

    Task<CheckoutSessionDto> CreateCheckoutAsync(string planCode, CancellationToken cancellationToken = default);

    Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(
        long orderCode,
        CancellationToken cancellationToken = default);

    Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(
        string voucherCode,
        CancellationToken cancellationToken = default);
}

public sealed class BillingService(ICloudApiClient api) : IBillingService
{
    public async Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await api.GetBillingPlansAsync(cancellationToken).ConfigureAwait(false);
        return response?.Plans ?? [];
    }

    public Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(
        CancellationToken cancellationToken = default) =>
        api.GetSubscriptionStatusAsync(cancellationToken);

    public Task<CheckoutSessionDto> CreateCheckoutAsync(
        string planCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planCode);
        return api.CreateCheckoutAsync(new CreateCheckoutRequest(planCode.Trim()), cancellationToken);
    }

    public Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(
        long orderCode,
        CancellationToken cancellationToken = default) =>
        api.CompleteSandboxCheckoutAsync(new SandboxCompleteCheckoutRequest(orderCode), cancellationToken);

    public Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(
        string voucherCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(voucherCode);
        return api.RedeemSchoolVoucherAsync(new RedeemVoucherRequest(voucherCode.Trim()), cancellationToken);
    }
}

/// <summary>
/// Holds the current family subscription state across tabs and reacts instantly
/// to <c>subscription_updated</c> WSS push notifications (ADR-25 §3.2).
/// </summary>
public sealed class SubscriptionStateStore : IDisposable
{
    private readonly IBillingService _billing;
    private readonly AppState _appState;
    private readonly PushEventHub? _pushEvents;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly object _stateLock = new();

    private FamilySubscriptionStatusDto? _currentStatus;
    private bool _disposed;

    public SubscriptionStateStore(
        IBillingService billing,
        AppState appState,
        PushEventHub? pushEvents = null)
    {
        _billing = billing ?? throw new ArgumentNullException(nameof(billing));
        _appState = appState ?? throw new ArgumentNullException(nameof(appState));
        _pushEvents = pushEvents;

        if (_pushEvents is not null)
            _pushEvents.Received += OnPushReceived;
    }

    public event Action<FamilySubscriptionStatusDto?>? Changed;

    public FamilySubscriptionStatusDto? CurrentStatus
    {
        get
        {
            lock (_stateLock)
            {
                return _currentStatus;
            }
        }
    }

    public bool IsPaywallRequired
    {
        get
        {
            if (!_appState.IsLinked)
                return false;

            var current = CurrentStatus;
            if (current is null)
                return false;

            return !HasMobileAccess(current);
        }
    }

    public bool HasEntitlement(string entitlementCode)
    {
        if (string.IsNullOrWhiteSpace(entitlementCode))
            return false;

        var current = CurrentStatus;
        return current is not null
            && current.Entitlements.Contains(entitlementCode.Trim(), StringComparer.Ordinal);
    }

    public static bool HasMobileAccess(FamilySubscriptionStatusDto? status) =>
        status is not null
        && status.Status is SubscriptionStatusCode.Trialing
            or SubscriptionStatusCode.Active
            or SubscriptionStatusCode.GracePeriod
        && status.Entitlements.Contains(EntitlementCodes.MobileAppAccess, StringComparer.Ordinal);

    public async Task<FamilySubscriptionStatusDto?> RefreshAsync(
        CancellationToken cancellationToken = default)
    {
        var preSnapshot = _appState.GetLinkSnapshot();
        if (!preSnapshot.IsLinked || preSnapshot.IsTransitioning || preSnapshot.FamilyId is not { } expectedFamilyId)
        {
            if (!preSnapshot.IsLinked && !preSnapshot.IsTransitioning)
                Clear();
            return null;
        }

        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var gateSnapshot = _appState.GetLinkSnapshot();
            if (!gateSnapshot.IsLinked
                || gateSnapshot.IsTransitioning
                || gateSnapshot.LinkGeneration != preSnapshot.LinkGeneration
                || gateSnapshot.FamilyId != expectedFamilyId)
            {
                if (!gateSnapshot.IsLinked && !gateSnapshot.IsTransitioning)
                    Clear();
                return CurrentStatus;
            }

            var fresh = await _billing.GetSubscriptionStatusAsync(cancellationToken).ConfigureAwait(false);

            var postSnapshot = _appState.GetLinkSnapshot();
            if (!postSnapshot.IsLinked
                || postSnapshot.IsTransitioning
                || postSnapshot.LinkGeneration != gateSnapshot.LinkGeneration
                || postSnapshot.FamilyId != expectedFamilyId
                || (fresh is not null && fresh.FamilyId != Guid.Empty && fresh.FamilyId != expectedFamilyId))
            {
                if (!postSnapshot.IsLinked && !postSnapshot.IsTransitioning)
                    Clear();
                return CurrentStatus;
            }

            Apply(fresh);
            return fresh;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public void Apply(FamilySubscriptionStatusDto? status)
    {
        lock (_stateLock)
        {
            _currentStatus = status;
        }

        Changed?.Invoke(status);
    }

    public void Clear() => Apply(null);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_pushEvents is not null)
            _pushEvents.Received -= OnPushReceived;
        _refreshGate.Dispose();
    }

    private void OnPushReceived(PushNotificationPayload payload)
    {
        if (payload.Type != PushNotificationType.SubscriptionUpdated || !_appState.IsLinked)
            return;

        _ = RefreshSilentlyAsync();
    }

    private async Task RefreshSilentlyAsync()
    {
        try
        {
            await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Foreground screens can still manually retry if offline.
        }
    }
}
