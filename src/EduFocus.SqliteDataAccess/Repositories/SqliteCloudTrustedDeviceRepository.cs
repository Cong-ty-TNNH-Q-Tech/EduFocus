using EduFocus.Domain.Entities;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

public sealed class SqliteCloudTrustedDeviceRepository : ICloudTrustedDeviceRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteCloudTrustedDeviceRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<CloudTrustedDevice>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        return await context.CloudTrustedDevices
            .AsNoTracking()
            .OrderBy(x => x.PinnedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<CloudTrustedDevice?> GetByDeviceIdAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        if (deviceId == Guid.Empty)
            return null;

        await using var context = _contextFactory.CreateDbContext();
        return await context.CloudTrustedDevices
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.DeviceId == deviceId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpsertAsync(
        CloudTrustedDevice device,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        await using var context = _contextFactory.CreateDbContext();
        await using var transaction = await context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.CloudTrustedDevices
            .Where(x => x.DeviceId == device.DeviceId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        context.CloudTrustedDevices.Add(device);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteByDeviceIdAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        if (deviceId == Guid.Empty)
            return;

        await using var context = _contextFactory.CreateDbContext();
        await context.CloudTrustedDevices
            .Where(x => x.DeviceId == deviceId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        await context.CloudTrustedDevices.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
