using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;

namespace EduFocus.Ports.Outbound.Persistence;

/// <summary>
/// Persists parent/system audit events in the AuditLogs table. Audit entries
/// are separate from the technical file log (database schema §12).
/// </summary>
public interface IAuditLogRepository
{
    Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the oldest rows of one event type at or after
    /// <paramref name="fromUtc"/>. Used by the cloud security producer, which
    /// reads only tamper markers and never exposes audit text off the device.
    /// </summary>
    Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Keyset-paginated variant of <see cref="ListByTypeSinceAsync(AuditEventType, DateTime, int, CancellationToken)"/>
    /// starting strictly after <paramref name="afterCreatedAtUtc"/> / <paramref name="afterId"/>.
    /// </summary>
    Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        int limit,
        DateTime? afterCreatedAtUtc,
        AuditLogId? afterId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the total count and newest <see cref="AuditLog.OccurredAtUtc"/> timestamp
    /// for <paramref name="eventType"/> at or after <paramref name="fromUtc"/> (#209).
    /// </summary>
    async Task<(int Count, DateTime? LatestOccurredAtUtc)> SummarizeByTypeSinceAsync(
        AuditEventType eventType,
        DateTime fromUtc,
        CancellationToken cancellationToken = default)
    {
        const int pageSize = 100;
        var total = 0;
        DateTime? latestUtc = null;
        DateTime? cursorCreatedAt = null;
        AuditLogId? cursorId = null;

        while (true)
        {
            var page = await ListByTypeSinceAsync(
                    eventType,
                    fromUtc,
                    pageSize,
                    cursorCreatedAt,
                    cursorId,
                    cancellationToken)
                .ConfigureAwait(false);
            if (page.Count == 0)
                break;

            total += page.Count;
            foreach (var entry in page)
            {
                if (latestUtc is null || entry.OccurredAtUtc > latestUtc.Value)
                    latestUtc = entry.OccurredAtUtc;
            }

            if (page.Count < pageSize)
                break;

            var last = page[^1];
            if (cursorCreatedAt == last.CreatedAtUtc && cursorId == last.Id)
                break;

            cursorCreatedAt = last.CreatedAtUtc;
            cursorId = last.Id;
        }

        return (total, latestUtc);
    }
}
