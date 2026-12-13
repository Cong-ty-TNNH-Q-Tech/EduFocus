using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Outbound.Persistence;

/// <summary>Singleton application settings row (database schema §4).</summary>
public interface IAppSettingsRepository
{
    Task<AppSettings?> GetAsync(CancellationToken cancellationToken = default);

    Task AddAsync(AppSettings settings, CancellationToken cancellationToken = default);

    Task UpdateAsync(AppSettings settings, CancellationToken cancellationToken = default);

    async Task<bool> SetProtectionEnabledAsync(
        ProtectionSource source,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.EnableProtection(stamp, source);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> SetProtectionDisabledAsync(
        DateTime? scheduleOverrideUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        if (scheduleOverrideUntilUtc is { } until && until > stamp)
            settings.DisableProtectionWithScheduleOverride(until, stamp);
        else
            settings.DisableProtection(stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> ClearScheduleOverrideAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.ClearScheduleOverride(stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> SetScheduleOverrideUntilAsync(
        DateTime? scheduleOverrideUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        if (scheduleOverrideUntilUtc is { } until && until > stamp)
            settings.SetScheduleOverrideUntil(until, stamp);
        else
            settings.ClearScheduleOverride(stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> SetScheduleEnabledAsync(
        bool isEnabled,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.SetScheduleEnabled(isEnabled, stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> UpdatePrivacySettingsAsync(
        PrivacySettings privacySettings,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(privacySettings);

        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.UpdateMonitoring(privacySettings.MonitoringEnabled, privacySettings.MonitorOnlyDuringClasses, stamp);
        settings.UpdateGazeAndYawnOptions(
            privacySettings.EnableEyeGazeTracking,
            privacySettings.EnableYawnDetection,
            privacySettings.AllowNoteTakingDownGaze,
            stamp);
        settings.UpdateThresholds(
            privacySettings.DistractionThresholdSeconds,
            privacySettings.AbsenceThresholdSeconds,
            privacySettings.SampleIntervalSeconds,
            stamp);
        settings.SetCameraDevice(privacySettings.CameraDeviceId, stamp);
        settings.UpdateRetention(
            privacySettings.ActivityRetentionDays,
            privacySettings.EventRetentionDays,
            privacySettings.SessionRetentionDays,
            stamp);
        settings.UpdateStartWithWindows(privacySettings.StartWithWindows, stamp);
        settings.UpdateUpdateCheck(privacySettings.UpdateCheckEnabled, stamp);
        settings.UpdateAppearance(privacySettings.Theme, privacySettings.Language, stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> UpdateGazeCalibrationAsync(
        double offsetX,
        double offsetY,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.SetGazeCalibrationOffset(offsetX, offsetY, stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> UpdateCameraDeviceAsync(
        string? cameraDeviceId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = nowUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : nowUtc;
        settings.SetCameraDevice(cameraDeviceId, stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> RecordCleanShutdownAsync(
        DateTime shutdownAtUtc,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
            return false;

        var stamp = shutdownAtUtc < settings.UpdatedAtUtc ? settings.UpdatedAtUtc : shutdownAtUtc;
        settings.RecordCleanShutdown(stamp);
        await UpdateAsync(settings, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
