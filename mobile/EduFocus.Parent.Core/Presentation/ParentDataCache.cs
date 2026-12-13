using System.Text.Json;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

public sealed record DailyCacheEntry(DateTimeOffset SavedAtUtc, List<DailySummaryDto> Days);

public sealed record NotificationsCacheEntry(
    DateTimeOffset SavedAtUtc,
    List<NotificationDto> Items,
    string? NextBefore);

public sealed record ProtectionCacheEntry(
    DateTimeOffset SavedAtUtc,
    ProtectionStateDto State);

/// <summary>
/// Small non-secret cache of aggregated data so the screens can open with the
/// last known values while offline. Never stores tokens or raw activity.
/// </summary>
public sealed class ParentDataCache(
    IKeyValueStore store,
    Func<DateTimeOffset>? clock = null,
    TimeSpan? maxAge = null)
{
    public const string DailyKey = "edufocus.parent.cache.daily";
    public const string NotificationsKey = "edufocus.parent.cache.notifications";
    public const string ProtectionKey = "edufocus.parent.cache.protection";
    public const string ProtectionDevicesIndexKey = "edufocus.parent.cache.protection.devices";

    /// <summary>
    /// Retains at least 35 calendar days so 31-day report history survives
    /// single-day Overview merges and timezone boundary shifts (#175).
    /// </summary>
    public const int MaxCachedDailyDays = 35;

    private static readonly TimeSpan DefaultProtectionMaxAge = TimeSpan.FromHours(24);
    private readonly object _sync = new();
    private readonly TimeSpan _maxAge = maxAge ?? TimeSpan.FromDays(7);
    private readonly TimeSpan _protectionMaxAge = maxAge is { } custom && custom < DefaultProtectionMaxAge
        ? custom
        : DefaultProtectionMaxAge;

    public void SaveDaily(IReadOnlyList<DailySummaryDto> days)
    {
        lock (_sync)
        {
            Save(DailyKey, new DailyCacheEntry(Now(), NormalizeDailyWindow(days)));
        }
    }

    public void MergeDaily(IReadOnlyList<DailySummaryDto> days)
    {
        lock (_sync)
        {
            var merged = new Dictionary<DateOnly, DailySummaryDto>();
            var existing = Read<DailyCacheEntry>(DailyKey);
            if (existing is not null && IsFresh(existing.SavedAtUtc))
            {
                foreach (var day in existing.Days)
                    merged[day.LocalDate] = day;
            }

            foreach (var day in days)
            {
                if (!merged.TryGetValue(day.LocalDate, out var current)
                    || day.GeneratedAtUtc >= current.GeneratedAtUtc)
                {
                    merged[day.LocalDate] = day;
                }
            }

            Save(DailyKey, new DailyCacheEntry(Now(), NormalizeDailyWindow(merged.Values)));
        }
    }

    public bool TryGetDaily(out IReadOnlyList<DailySummaryDto> days, out DateTimeOffset savedAt)
    {
        lock (_sync)
        {
            days = [];
            savedAt = default;
            var entry = Read<DailyCacheEntry>(DailyKey);
            if (entry is null || !IsFresh(entry.SavedAtUtc))
                return false;

            days = entry.Days;
            savedAt = entry.SavedAtUtc;
            return true;
        }
    }

    public void SaveNotifications(NotificationListResponse page)
    {
        lock (_sync)
        {
            Save(NotificationsKey, new NotificationsCacheEntry(Now(), page.Items.ToList(), page.NextBefore));
        }
    }

    public bool TryGetNotifications(out NotificationListResponse page, out DateTimeOffset savedAt)
    {
        lock (_sync)
        {
            page = new NotificationListResponse([], null);
            savedAt = default;
            var entry = Read<NotificationsCacheEntry>(NotificationsKey);
            if (entry is null || !IsFresh(entry.SavedAtUtc))
                return false;

            page = new NotificationListResponse(entry.Items, entry.NextBefore);
            savedAt = entry.SavedAtUtc;
            return true;
        }
    }

    public void SaveProtectionState(ProtectionStateDto state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_sync)
        {
            var entry = new ProtectionCacheEntry(Now(), state);
            Save(ProtectionKey, entry);
            if (state.DeviceId != Guid.Empty)
            {
                Save(DeviceProtectionKey(state.DeviceId), entry);
                var indexedIds = Read<List<Guid>>(ProtectionDevicesIndexKey) ?? [];
                if (!indexedIds.Contains(state.DeviceId))
                {
                    indexedIds.Add(state.DeviceId);
                    Save(ProtectionDevicesIndexKey, indexedIds);
                }
            }
        }
    }

    public bool TryGetProtectionState(out ProtectionStateDto? state, out DateTimeOffset savedAt) =>
        TryGetProtectionState(deviceId: null, out state, out savedAt);

    public bool TryGetProtectionState(
        Guid? deviceId,
        out ProtectionStateDto? state,
        out DateTimeOffset savedAt)
    {
        lock (_sync)
        {
            state = null;
            savedAt = default;

            if (deviceId is { } id && id != Guid.Empty)
            {
                var deviceEntry = Read<ProtectionCacheEntry>(DeviceProtectionKey(id));
                if (deviceEntry?.State is not null && Now() - deviceEntry.SavedAtUtc <= _protectionMaxAge)
                {
                    state = deviceEntry.State;
                    savedAt = deviceEntry.SavedAtUtc;
                    return true;
                }

                var fallbackEntry = Read<ProtectionCacheEntry>(ProtectionKey);
                if (fallbackEntry?.State is not null
                    && fallbackEntry.State.DeviceId == id
                    && Now() - fallbackEntry.SavedAtUtc <= _protectionMaxAge)
                {
                    state = fallbackEntry.State;
                    savedAt = fallbackEntry.SavedAtUtc;
                    return true;
                }

                return false;
            }

            var entry = Read<ProtectionCacheEntry>(ProtectionKey);
            if (entry?.State is null || Now() - entry.SavedAtUtc > _protectionMaxAge)
                return false;

            state = entry.State;
            savedAt = entry.SavedAtUtc;
            return true;
        }
    }

    public void RemoveProtectionState(Guid? deviceId = null)
    {
        lock (_sync)
        {
            if (deviceId is { } id && id != Guid.Empty)
            {
                store.Remove(DeviceProtectionKey(id));
                var defaultEntry = Read<ProtectionCacheEntry>(ProtectionKey);
                if (defaultEntry?.State?.DeviceId == id)
                {
                    store.Remove(ProtectionKey);
                }

                var indexedIds = Read<List<Guid>>(ProtectionDevicesIndexKey);
                if (indexedIds is not null && indexedIds.Remove(id))
                {
                    Save(ProtectionDevicesIndexKey, indexedIds);
                }

                return;
            }

            ClearAllProtectionStates();
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            store.Remove(DailyKey);
            store.Remove(NotificationsKey);
            ClearAllProtectionStates();
        }
    }

    private void ClearAllProtectionStates()
    {
        store.Remove(ProtectionKey);
        var indexedIds = Read<List<Guid>>(ProtectionDevicesIndexKey);
        if (indexedIds is not null)
        {
            foreach (var id in indexedIds)
            {
                store.Remove(DeviceProtectionKey(id));
            }
        }

        store.Remove(ProtectionDevicesIndexKey);
    }

    private static string DeviceProtectionKey(Guid deviceId) =>
        $"{ProtectionKey}.{deviceId:D}";

    private DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.UtcNow;

    private bool IsFresh(DateTimeOffset savedAt) => Now() - savedAt <= _maxAge;

    private static List<DailySummaryDto> NormalizeDailyWindow(IEnumerable<DailySummaryDto> source)
    {
        var deduplicated = source
            .GroupBy(day => day.LocalDate)
            .Select(group => group.OrderByDescending(day => day.GeneratedAtUtc).First())
            .OrderByDescending(day => day.LocalDate)
            .ToList();
        if (deduplicated.Count == 0)
            return [];

        var newestDate = deduplicated[0].LocalDate;
        var oldestAllowedDate = newestDate.AddDays(-(MaxCachedDailyDays - 1));
        return deduplicated
            .Where(day => day.LocalDate >= oldestAllowedDate)
            .Take(MaxCachedDailyDays)
            .ToList();
    }

    private void Save<T>(string key, T value)
    {
        try
        {
            store.Set(key, JsonSerializer.Serialize(value, ApiJson.Options));
        }
        catch (JsonException)
        {
            store.Remove(key);
        }
    }

    private T? Read<T>(string key) where T : class
    {
        var raw = store.Get(key);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(raw, ApiJson.Options);
        }
        catch (JsonException)
        {
            store.Remove(key);
            return null;
        }
    }
}
