using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.SqliteDataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Repositories;

/// <summary>
/// SQLite persistence for the singleton <see cref="AppSettings"/> row
/// (database schema §4).
/// </summary>
public sealed class SqliteAppSettingsRepository : IAppSettingsRepository
{
    private readonly SqliteDbContextFactory _contextFactory;

    public SqliteAppSettingsRepository(SqliteDbContextFactory contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<AppSettings?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var context = _contextFactory.CreateDbContext();
        return await context.AppSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task AddAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using var context = _contextFactory.CreateDbContext();
        await using var transaction = await context
            .BeginImmediateTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        if (await context.AppSettings.AnyAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("Application settings are already initialized.");

        context.AppSettings.Add(settings);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using var context = _contextFactory.CreateDbContext();
        context.AppSettings.Update(settings);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SetProtectionEnabledAsync(
        ProtectionSource source,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(source) || source == ProtectionSource.None)
            throw new ArgumentOutOfRangeException(nameof(source), source, "A valid protection source is required.");
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.ProtectionEnabled, true)
                    .SetProperty(x => x.ProtectionSource, source)
                    .SetProperty(x => x.ScheduleOverrideUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.LastCleanShutdownAtUtc, (DateTime?)null)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> SetProtectionDisabledAsync(
        DateTime? scheduleOverrideUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));
        if (scheduleOverrideUntilUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("The override timestamp must be UTC.", nameof(scheduleOverrideUntilUtc));

        var effectiveOverride = scheduleOverrideUntilUtc is { } until && until > nowUtc
            ? until
            : (DateTime?)null;

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.ProtectionEnabled, false)
                    .SetProperty(x => x.ProtectionSource, ProtectionSource.None)
                    .SetProperty(x => x.ScheduleOverrideUntilUtc, effectiveOverride)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> ClearScheduleOverrideAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.ScheduleOverrideUntilUtc, (DateTime?)null)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }
}
