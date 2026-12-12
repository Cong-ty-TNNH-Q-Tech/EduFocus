using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

/// <summary>
/// SQLite-backed persistence for parent/system audit events. Technical file
/// logs never replace these rows (database schema §12).
/// </summary>
public sealed class SqliteAuditLogRepository : IAuditLogRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteAuditLogRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditLog);

        await using var context = _contextFactory.CreateDbContext();
        context.AuditLogs.Add(auditLog);
        await context.SaveChangesAsync(cancellationToken);
    }

    public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        ListByTypeSinceAsync(eventType, fromUtc, limit, null, null, cancellationToken);

    public async Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        int limit,
        DateTime? afterCreatedAtUtc,
        Domain.ValueObjects.AuditLogId? afterId,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit));

        await using var context = _contextFactory.CreateDbContext();

        // IX_AuditLogs_EventType keeps the tamper scan narrow; only markers are
        // read and descriptions never leave the device.
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(x => x.EventType == eventType && x.OccurredAtUtc >= fromUtc);

        if (afterCreatedAtUtc is { } cursorTime && afterId is { } cursorId)
        {
            query = query.Where(x =>
                x.CreatedAtUtc > cursorTime
                || (x.CreatedAtUtc == cursorTime && x.Id.CompareTo(cursorId) > 0));
        }

        return await query
            .OrderBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<(int Count, DateTime? LatestOccurredAtUtc)> SummarizeByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(x => x.EventType == eventType && x.OccurredAtUtc >= fromUtc);

        var count = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (count == 0)
            return (0, null);

        var latest = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.CreatedAtUtc)
            .Select(x => (DateTime?)x.OccurredAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return (count, latest);
    }
}
