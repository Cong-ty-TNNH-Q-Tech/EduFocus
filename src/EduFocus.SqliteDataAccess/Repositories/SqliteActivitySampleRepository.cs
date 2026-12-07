using EduFocus.Domain.Entities;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

/// <summary>Foreground activity sample persistence (database schema §9).</summary>
public sealed class SqliteActivitySampleRepository : IActivitySampleRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteActivitySampleRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task AddAsync(ActivitySample sample, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sample);

        await using var context = _contextFactory.CreateDbContext();
        context.ActivitySamples.Add(sample);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReportActivitySample>> ListForReportAsync(
        IReadOnlyCollection<StudySessionId> sessionIds,
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        if (maxCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCount), maxCount, "The sample limit must be positive.");
        if (sessionIds.Count == 0)
            return [];

        var ids = sessionIds.Distinct().ToArray();

        await using var context = _contextFactory.CreateDbContext();

        // IX_ActivitySamples_SessionId_SampledAtUtc serves the IN filter and
        // the newest-first ordering; only report-safe fields are projected.
        return await context.ActivitySamples
            .AsNoTracking()
            .Where(x => ids.Contains(x.SessionId) && x.DurationSeconds > x.IdleSeconds)
            .OrderByDescending(x => x.SampledAtUtc)
            .Take(maxCount)
            .Select(x => new ReportActivitySample(
                x.SessionId,
                x.SampledAtUtc,
                x.DurationSeconds - x.IdleSeconds,
                x.Category,
                x.AppName,
                x.Domain))
            .ToListAsync(cancellationToken);
    }

    public async Task<SessionActivitySummary> GetSessionActivitySummaryAsync(
        StudySessionId sessionId,
        int maxItems,
        CancellationToken cancellationToken = default)
    {
        if (maxItems <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxItems), maxItems, "The item limit must be positive.");

        await using var context = _contextFactory.CreateDbContext();

        var rows = await context.ActivitySamples
            .AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.DurationSeconds > x.IdleSeconds)
            .Select(x => new
            {
                x.AppName,
                x.Domain,
                Seconds = x.DurationSeconds - x.IdleSeconds
            })
            .ToListAsync(cancellationToken);

        // Grouping happens in memory because DomainName is a converted value
        // object; a session only ever holds a bounded set of distinct names.
        var apps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var websites = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var totalSeconds = 0;

        foreach (var row in rows)
        {
            totalSeconds += row.Seconds;

            var domain = row.Domain?.Value;
            if (!string.IsNullOrWhiteSpace(domain))
            {
                var key = domain.Trim();
                websites[key] = websites.GetValueOrDefault(key) + row.Seconds;
                continue;
            }

            var appName = row.AppName?.Trim();
            if (!string.IsNullOrWhiteSpace(appName))
                apps[appName] = apps.GetValueOrDefault(appName) + row.Seconds;
        }

        var (appItems, appsTruncated) = BuildItems(apps, maxItems);
        var (websiteItems, websitesTruncated) = BuildItems(websites, maxItems);

        return new SessionActivitySummary(
            appItems,
            websiteItems,
            appsTruncated,
            websitesTruncated,
            totalSeconds);
    }

    private static (IReadOnlyList<SessionActivityItem> Items, bool Truncated) BuildItems(
        Dictionary<string, int> totals,
        int maxItems)
    {
        var ordered = totals
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Select(x => new SessionActivityItem(x.Key, x.Value))
            .ToList();

        var truncated = ordered.Count > maxItems;
        return truncated ? (ordered.Take(maxItems).ToList(), true) : (ordered, false);
    }
}
