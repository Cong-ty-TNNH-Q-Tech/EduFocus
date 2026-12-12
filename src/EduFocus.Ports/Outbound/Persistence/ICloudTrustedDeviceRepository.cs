using EduFocus.Domain.Entities;

namespace EduFocus.Ports.Outbound.Persistence;

public interface ICloudTrustedDeviceRepository
{
    Task<IReadOnlyList<CloudTrustedDevice>> ListAsync(CancellationToken cancellationToken = default);

    Task<CloudTrustedDevice?> GetByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default);

    Task UpsertAsync(CloudTrustedDevice device, CancellationToken cancellationToken = default);

    Task DeleteByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
