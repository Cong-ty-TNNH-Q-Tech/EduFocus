using EduFocus.Domain.Entities;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

/// <summary>
/// SQLCipher-backed storage for the desktop's active offline Ed25519 license
/// lease (ADR-25 §3.3). Keeps at most one lease row per desktop installation so
/// re-pairing or refreshing atomically replaces any prior lease.
/// </summary>
public sealed class SqliteLicenseLeaseRepository : ILicenseLeaseRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteLicenseLeaseRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<LicenseLease?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        return await context.LicenseLeases
            .AsNoTracking()
            .OrderByDescending(x => x.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpsertAsync(LicenseLease lease, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lease);

        await using var context = _contextFactory.CreateDbContext();
        await using var transaction = await context
            .BeginImmediateTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.LicenseLeases.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.LicenseLeases.Add(lease);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        await context.LicenseLeases.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
