using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Inbound;

public interface ILicenseEntitlementUseCase
{
    Task<LocalLicenseStatusSnapshot> GetCurrentStatusAsync(CancellationToken cancellationToken = default);

    Task<bool> HasEntitlementAsync(string entitlementCode, CancellationToken cancellationToken = default);

    bool HasCachedEntitlement(string entitlementCode);

    Task<LocalLicenseStatusSnapshot> RefreshFromCloudAsync(CancellationToken cancellationToken = default);

    Task RefreshIfDueAsync(TimeSpan refreshInterval, CancellationToken cancellationToken = default);

    void InvalidateCache();
}
