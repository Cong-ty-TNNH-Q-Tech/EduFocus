using EduFocus.Domain.Entities;

namespace EduFocus.Ports.Outbound.Persistence;

public interface ILicenseLeaseRepository
{
    Task<LicenseLease?> GetAsync(CancellationToken cancellationToken = default);

    Task UpsertAsync(LicenseLease lease, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
