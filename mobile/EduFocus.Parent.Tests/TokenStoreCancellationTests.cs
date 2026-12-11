using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Tests;

public sealed class TokenStoreCancellationTests
{
    [Fact]
    public async Task Precancelled_token_throws_without_touching_backend()
    {
        var backend = new FakeSecureBackend();
        var store = new SecretBackendTokenStore(backend);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.GetTokenAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveTokenAsync("efm_1", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ClearAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.GetPendingRevokeTokenAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SavePendingRevokeTokenAsync("efm_old", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ClearPendingRevokeTokenAsync(cts.Token));

        Assert.Equal(0, backend.CallCount);
    }

    [Fact]
    public async Task Midflight_cancellation_aborts_blocked_backend_read_and_write()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var backend = new FakeSecureBackend(gate.Task);
        var store = new SecretBackendTokenStore(backend);

        using var readCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.GetTokenAsync(readCts.Token));

        using var writeCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveTokenAsync("efm_1", writeCts.Token));
    }

    [Fact]
    public async Task Store_persists_and_clears_active_and_pending_revoke_tokens()
    {
        var backend = new FakeSecureBackend();
        var store = new SecretBackendTokenStore(backend);

        await store.SaveTokenAsync("efm_live");
        await store.SavePendingRevokeTokenAsync("efm_pending");

        Assert.Equal("efm_live", await store.GetTokenAsync());
        Assert.Equal("efm_pending", await store.GetPendingRevokeTokenAsync());

        await store.ClearAsync();
        Assert.Null(await store.GetTokenAsync());
        Assert.Equal("efm_pending", await store.GetPendingRevokeTokenAsync());

        await store.ClearPendingRevokeTokenAsync();
        Assert.Null(await store.GetPendingRevokeTokenAsync());
    }

    private sealed class FakeSecureBackend(Task? gate = null) : ISecureKeyValueBackend
    {
        private readonly Dictionary<string, string> _items = new(StringComparer.Ordinal);

        public int CallCount { get; private set; }

        public async Task<string?> GetAsync(string key)
        {
            CallCount++;
            if (gate is not null)
            {
                await gate;
            }

            return _items.TryGetValue(key, out var value) ? value : null;
        }

        public async Task SetAsync(string key, string value)
        {
            CallCount++;
            if (gate is not null)
            {
                await gate;
            }

            _items[key] = value;
        }

        public bool Remove(string key)
        {
            CallCount++;
            return _items.Remove(key);
        }
    }
}
