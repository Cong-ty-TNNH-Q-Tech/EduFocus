using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class SessionExpiryServiceTests
{
    [Fact]
    public async Task Unauthorized_clears_link_and_cache_and_raises_once()
    {
        var keyValue = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(keyValue)
        {
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.NewGuid(),
            DesktopName = "Student PC",
            TimeZoneId = "Asia/Ho_Chi_Minh",
        };
        var tokens = new MemoryTokenStore("efm_token");
        var state = new AppState { IsLinked = true, FamilyId = settings.FamilyId, DeviceId = settings.DeviceId };
        var cache = new ParentDataCache(keyValue);
        cache.SaveDaily([TestSummaries.Daily(new DateOnly(2026, 11, 17))]);
        var session = new SessionExpiryService(tokens, state, settings, cache);
        var raised = 0;
        session.Expired += () => raised++;

        await session.HandleUnauthorizedAsync();
        await session.HandleUnauthorizedAsync();

        Assert.Equal(1, raised);
        Assert.Null(tokens.Token);
        Assert.False(state.IsLinked);
        Assert.Null(settings.FamilyId);
        Assert.False(cache.TryGetDaily(out _, out _));
    }

    [Fact]
    public async Task Reset_allows_the_event_again_after_repairing()
    {
        var keyValue = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(keyValue);
        var tokens = new MemoryTokenStore("efm_token");
        var state = new AppState { IsLinked = true };
        var session = new SessionExpiryService(tokens, state, settings, new ParentDataCache(keyValue));
        var raised = 0;
        session.Expired += () => raised++;

        await session.HandleUnauthorizedAsync();
        session.Reset();
        state.IsLinked = true;
        await session.HandleUnauthorizedAsync();

        Assert.Equal(2, raised);
    }

    [Fact]
    public async Task Clear_local_does_not_raise_the_expiry_event()
    {
        var keyValue = new FakeKeyValueStore();
        var session = new SessionExpiryService(
            new MemoryTokenStore("efm_token"),
            new AppState { IsLinked = true },
            new ParentSettingsStore(keyValue),
            new ParentDataCache(keyValue));
        var raised = 0;
        session.Expired += () => raised++;

        await session.ClearLocalAsync();

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task Stale_401_from_earlier_link_generation_never_wipes_newly_claimed_pairing()
    {
        var keyValue = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(keyValue);
        var tokens = new MemoryTokenStore("efm_old_token");
        var state = new AppState { IsLinked = true, FamilyId = Guid.NewGuid(), DeviceId = Guid.NewGuid() };
        var cache = new ParentDataCache(keyValue);
        var session = new SessionExpiryService(tokens, state, settings, cache);
        var raised = 0;
        session.Expired += () => raised++;

        // Request started on old link generation (gen 0).
        var oldGen = state.LinkGeneration;
        var stale401 = new EduFocus.Parent.Core.Services.CloudApiException(
            401,
            "invalid_token",
            "Expired old token",
            linkGeneration: oldGen);

        // User completes re-pairing -> advances generation and saves new token + settings.
        var newFamilyId = Guid.NewGuid();
        var newDeviceId = Guid.NewGuid();
        await session.PrepareForLinkTransitionAsync();
        await tokens.SaveTokenAsync("efm_new_token");
        state.IsLinked = true;
        state.FamilyId = newFamilyId;
        state.DeviceId = newDeviceId;
        settings.FamilyId = newFamilyId;
        settings.DeviceId = newDeviceId;

        // Now the late 401 from the old link arrives -> MUST be ignored completely!
        await session.HandleUnauthorizedAsync(stale401);

        Assert.Equal(0, raised);
        Assert.Equal("efm_new_token", tokens.Token);
        Assert.True(state.IsLinked);
        Assert.Equal(newFamilyId, state.FamilyId);
        Assert.Equal(newDeviceId, settings.DeviceId);
    }

    [Fact]
    public async Task In_flight_401_cleanup_is_serialized_before_new_pairing_commits()
    {
        var clearStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseClear = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tokens = new BlockingClearTokenStore("efm_old_token", clearStarted, releaseClear);

        var keyValue = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(keyValue)
        {
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.NewGuid(),
        };
        var state = new AppState
        {
            IsLinked = true,
            FamilyId = settings.FamilyId,
            DeviceId = settings.DeviceId,
        };
        var session = new SessionExpiryService(tokens, state, settings, new ParentDataCache(keyValue));
        var expiredEvents = 0;
        session.Expired += () => expiredEvents++;

        var oldGen = state.LinkGeneration;
        var inFlight401 = session.HandleUnauthorizedAsync(oldGen);
        await clearStarted.Task;

        // Start re-pairing transition while ClearAsync is blocked mid-execution.
        var transitionTask = Task.Run(async () =>
        {
            await session.PrepareForLinkTransitionAsync();
            await tokens.SaveTokenAsync("efm_fresh_paired_token");
            var newFam = Guid.NewGuid();
            var newDev = Guid.NewGuid();
            state.IsLinked = true;
            state.FamilyId = newFam;
            state.DeviceId = newDev;
            settings.FamilyId = newFam;
            settings.DeviceId = newDev;
        });

        releaseClear.SetResult();
        await Task.WhenAll(inFlight401, transitionTask);

        Assert.Equal("efm_fresh_paired_token", tokens.Token);
        Assert.True(state.IsLinked);
        Assert.NotNull(settings.FamilyId);
        Assert.Equal(0, expiredEvents);
    }

    private sealed class BlockingClearTokenStore(
        string initialToken,
        TaskCompletionSource clearStarted,
        TaskCompletionSource releaseClear)
        : EduFocus.Parent.Core.Services.ITokenStore
    {
        public string? Token { get; private set; } = initialToken;

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Token);

        public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            Token = token;
            return Task.CompletedTask;
        }

        public async Task ClearAsync(CancellationToken cancellationToken = default)
        {
            clearStarted.TrySetResult();
            await releaseClear.Task;
            Token = null;
        }
    }
}
