using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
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

    public async Task<bool> SetScheduleOverrideUntilAsync(
        DateTime? scheduleOverrideUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));
        if (scheduleOverrideUntilUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("The override timestamp must be UTC.", nameof(scheduleOverrideUntilUtc));

        if (scheduleOverrideUntilUtc is not { } until || until <= nowUtc)
            return await ClearScheduleOverrideAsync(nowUtc, cancellationToken);

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.ScheduleOverrideUntilUtc, (DateTime?)until)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> SetScheduleEnabledAsync(
        bool isEnabled,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        await using var context = _contextFactory.CreateDbContext();
        var affected = isEnabled
            ? await context.AppSettings
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.ScheduleEnabled, true)
                        .SetProperty(
                            x => x.UpdatedAtUtc,
                            x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                    cancellationToken)
            : await context.AppSettings
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.ScheduleEnabled, false)
                        .SetProperty(x => x.ScheduleOverrideUntilUtc, (DateTime?)null)
                        .SetProperty(
                            x => x.UpdatedAtUtc,
                            x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                    cancellationToken);

        return affected > 0;
    }

    public async Task<bool> UpdatePrivacySettingsAsync(
        PrivacySettings privacySettings,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(privacySettings);
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        var validated = AppSettings.CreateDefault(nowUtc);
        validated.UpdateMonitoring(privacySettings.MonitoringEnabled, privacySettings.MonitorOnlyDuringClasses, nowUtc);
        validated.UpdateGazeAndYawnOptions(
            privacySettings.EnableEyeGazeTracking,
            privacySettings.EnableYawnDetection,
            privacySettings.AllowNoteTakingDownGaze,
            nowUtc);
        validated.UpdateThresholds(
            privacySettings.DistractionThresholdSeconds,
            privacySettings.AbsenceThresholdSeconds,
            privacySettings.SampleIntervalSeconds,
            nowUtc);
        validated.SetCameraDevice(privacySettings.CameraDeviceId, nowUtc);
        validated.UpdateRetention(
            privacySettings.ActivityRetentionDays,
            privacySettings.EventRetentionDays,
            privacySettings.SessionRetentionDays,
            nowUtc);
        validated.UpdateStartWithWindows(privacySettings.StartWithWindows, nowUtc);
        validated.UpdateUpdateCheck(privacySettings.UpdateCheckEnabled, nowUtc);
        validated.UpdateAppearance(privacySettings.Theme, privacySettings.Language, nowUtc);

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.MonitoringEnabled, validated.MonitoringEnabled)
                    .SetProperty(x => x.MonitorOnlyDuringClasses, validated.MonitorOnlyDuringClasses)
                    .SetProperty(x => x.EnableEyeGazeTracking, validated.EnableEyeGazeTracking)
                    .SetProperty(x => x.EnableYawnDetection, validated.EnableYawnDetection)
                    .SetProperty(x => x.AllowNoteTakingDownGaze, validated.AllowNoteTakingDownGaze)
                    .SetProperty(x => x.DistractionThresholdSeconds, validated.DistractionThresholdSeconds)
                    .SetProperty(x => x.AbsenceThresholdSeconds, validated.AbsenceThresholdSeconds)
                    .SetProperty(x => x.SampleIntervalSeconds, validated.SampleIntervalSeconds)
                    .SetProperty(x => x.CameraDeviceId, validated.CameraDeviceId)
                    .SetProperty(x => x.ActivityRetentionDays, validated.ActivityRetentionDays)
                    .SetProperty(x => x.EventRetentionDays, validated.EventRetentionDays)
                    .SetProperty(x => x.SessionRetentionDays, validated.SessionRetentionDays)
                    .SetProperty(x => x.StartWithWindows, validated.StartWithWindows)
                    .SetProperty(x => x.UpdateCheckEnabled, validated.UpdateCheckEnabled)
                    .SetProperty(x => x.Theme, validated.Theme)
                    .SetProperty(x => x.Language, validated.Language)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> UpdateGazeCalibrationAsync(
        double offsetX,
        double offsetY,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        var validated = AppSettings.CreateDefault(nowUtc);
        validated.SetGazeCalibrationOffset(offsetX, offsetY, nowUtc);

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.GazeCalibrationOffsetX, validated.GazeCalibrationOffsetX)
                    .SetProperty(x => x.GazeCalibrationOffsetY, validated.GazeCalibrationOffsetY)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> UpdateCameraDeviceAsync(
        string? cameraDeviceId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(nowUtc));

        var validated = AppSettings.CreateDefault(nowUtc);
        validated.SetCameraDevice(cameraDeviceId, nowUtc);

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.CameraDeviceId, validated.CameraDeviceId)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < nowUtc ? nowUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> RecordCleanShutdownAsync(
        DateTime shutdownAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (shutdownAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The timestamp must be UTC.", nameof(shutdownAtUtc));

        await using var context = _contextFactory.CreateDbContext();
        var affected = await context.AppSettings
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastCleanShutdownAtUtc, (DateTime?)shutdownAtUtc)
                    .SetProperty(
                        x => x.UpdatedAtUtc,
                        x => x.UpdatedAtUtc < shutdownAtUtc ? shutdownAtUtc : x.UpdatedAtUtc),
                cancellationToken);

        return affected > 0;
    }
}
