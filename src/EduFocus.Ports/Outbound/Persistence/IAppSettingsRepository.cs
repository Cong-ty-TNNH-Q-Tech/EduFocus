using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;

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
}
