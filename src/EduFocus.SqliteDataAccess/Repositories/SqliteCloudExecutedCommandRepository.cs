using EduFocus.Domain.Entities;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

public sealed class SqliteCloudExecutedCommandRepository : ICloudExecutedCommandRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteCloudExecutedCommandRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<CloudExecutedCommand?> GetAsync(
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        if (commandId == Guid.Empty)
            return null;

        await using var context = _contextFactory.CreateDbContext();
        return await context.CloudExecutedCommands
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CommandId == commandId, cancellationToken);
    }

    public async Task AddAsync(
        CloudExecutedCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var context = _contextFactory.CreateDbContext();
        var exists = await context.CloudExecutedCommands
            .AsNoTracking()
            .AnyAsync(c => c.CommandId == command.CommandId, cancellationToken);
        if (exists)
            return;

        context.CloudExecutedCommands.Add(command);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another worker pass already recorded this CommandId; keep first execution outcome.
        }
    }

    public async Task<int> DeleteOlderThanAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        return await context.CloudExecutedCommands
            .Where(c => c.AppliedAtUtc < cutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        await context.CloudExecutedCommands.ExecuteDeleteAsync(cancellationToken);
    }
}
