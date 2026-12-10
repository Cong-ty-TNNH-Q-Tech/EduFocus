using EduFocus.Domain.Entities;

namespace EduFocus.Ports.Outbound.Persistence;

public interface ICloudExecutedCommandRepository
{
    Task<CloudExecutedCommand?> GetAsync(
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        CloudExecutedCommand command,
        CancellationToken cancellationToken = default);

    Task<int> DeleteOlderThanAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
