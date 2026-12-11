using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class ParentDataCacheTests
{
    private static readonly DateOnly Today = new(2026, 11, 17);

    [Fact]
    public void Daily_summaries_round_trip_with_saved_time()
    {
        var now = new DateTimeOffset(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue, () => now);

        cache.SaveDaily([TestSummaries.Daily(Today, studySeconds: 8100)]);

        Assert.True(cache.TryGetDaily(out var days, out var savedAt));
        Assert.Equal(now, savedAt);
        var day = Assert.Single(days);
        Assert.Equal(Today, day.LocalDate);
        Assert.Equal(8100, day.StudySeconds);
        Assert.Equal(82.5, day.AttentionPercent);
    }

    [Fact]
    public void Notifications_round_trip_with_cursor()
    {
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue);
        var notification = TestNotifications.Notification();

        cache.SaveNotifications(new NotificationListResponse([notification], "cursor-1"));

        Assert.True(cache.TryGetNotifications(out var page, out _));
        var item = Assert.Single(page.Items);
        Assert.Equal(notification.Id, item.Id);
        Assert.Equal("cursor-1", page.NextBefore);
    }

    [Fact]
    public void Corrupted_cache_is_discarded()
    {
        var keyValue = new FakeKeyValueStore();
        keyValue.Set(ParentDataCache.DailyKey, "{not-json");
        var cache = new ParentDataCache(keyValue);

        Assert.False(cache.TryGetDaily(out _, out _));
        Assert.Null(keyValue.Get(ParentDataCache.DailyKey));
    }

    [Fact]
    public void Stale_cache_is_not_returned()
    {
        var now = new DateTimeOffset(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue, () => now);
        cache.SaveNotifications(new NotificationListResponse([TestNotifications.Notification()], null));

        now = now.AddDays(8);

        Assert.False(cache.TryGetNotifications(out _, out _));
    }

    [Fact]
    public void Clear_removes_all_entries_including_protection_state()
    {
        var now = new DateTimeOffset(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue, () => now);
        cache.SaveDaily([TestSummaries.Daily(Today)]);
        cache.SaveNotifications(new NotificationListResponse([], null));
        cache.SaveProtectionState(new ProtectionStateDto(
            Guid.NewGuid(),
            "Student PC",
            true,
            true,
            ProtectionStateSource.Schedule,
            null,
            now,
            now,
            now,
            now));

        Assert.True(cache.TryGetProtectionState(out var cachedProtection, out _));
        Assert.True(cachedProtection!.Enabled);

        cache.Clear();

        Assert.False(cache.TryGetDaily(out _, out _));
        Assert.False(cache.TryGetNotifications(out _, out _));
        Assert.False(cache.TryGetProtectionState(out _, out _));
    }

    [Fact]
    public void Protection_state_cache_expires_after_24_hours()
    {
        var now = new DateTimeOffset(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue, () => now);
        cache.SaveProtectionState(new ProtectionStateDto(
            Guid.NewGuid(),
            "Student PC",
            true,
            false,
            ProtectionStateSource.Remote,
            null,
            now,
            now,
            now,
            now));

        now = now.AddHours(25);

        Assert.False(cache.TryGetProtectionState(out _, out _));
    }

    [Fact]
    public void MergeDaily_preserves_31_day_history_after_single_day_overview_merge_and_keeps_latest_generation()
    {
        var now = new DateTimeOffset(2026, 11, 17, 3, 0, 0, TimeSpan.Zero);
        var keyValue = new FakeKeyValueStore();
        var cache = new ParentDataCache(keyValue, () => now);

        var thirtyOneDays = Enumerable.Range(0, ReportsViewModel.ExtendedRangeDays)
            .Select(offset => TestSummaries.Daily(Today.AddDays(-offset), studySeconds: 1800))
            .ToList();
        cache.MergeDaily(thirtyOneDays);

        // Simulate OverviewViewModel refreshing only today's summary with newer generatedAtUtc.
        var baseToday = thirtyOneDays[0];
        var updatedToday = baseToday with
        {
            StudySeconds = 5400,
            GeneratedAtUtc = baseToday.GeneratedAtUtc.AddMinutes(10),
        };
        cache.MergeDaily([updatedToday]);

        // An out-of-order older payload must not overwrite the newer cached generation.
        var staleToday = baseToday with
        {
            StudySeconds = 900,
            GeneratedAtUtc = baseToday.GeneratedAtUtc.AddMinutes(-5),
        };
        cache.MergeDaily([staleToday]);

        Assert.True(cache.TryGetDaily(out var cachedDays, out _));
        Assert.Equal(ReportsViewModel.ExtendedRangeDays, cachedDays.Count);
        Assert.Equal(Today, cachedDays[0].LocalDate);
        Assert.Equal(5400, cachedDays[0].StudySeconds);
        Assert.Equal(Today.AddDays(-30), cachedDays[^1].LocalDate);
    }
}
