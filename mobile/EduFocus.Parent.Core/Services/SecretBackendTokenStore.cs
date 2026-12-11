namespace EduFocus.Parent.Core.Services;

public interface ISecureKeyValueBackend
{
    Task<string?> GetAsync(string key);

    Task SetAsync(string key, string value);

    bool Remove(string key);
}

/// <summary>
/// Platform-neutral <see cref="ITokenStore"/> backed by an OS secure key-value provider
/// with strict <see cref="CancellationToken"/> enforcement on all reads, writes, and clears (#159).
/// </summary>
public class SecretBackendTokenStore(ISecureKeyValueBackend backend) : ITokenStore
{
    public const string TokenKey = "edufocus.parent.mobile_token";
    public const string PendingRevokeTokenKey = "edufocus.parent.pending_revoke_token";

    private readonly ISecureKeyValueBackend _backend =
        backend ?? throw new ArgumentNullException(nameof(backend));

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _backend.GetAsync(TokenKey).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        cancellationToken.ThrowIfCancellationRequested();
        await _backend.SetAsync(TokenKey, token).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _backend.Remove(TokenKey);
        return Task.CompletedTask;
    }

    public async Task<string?> GetPendingRevokeTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _backend.GetAsync(PendingRevokeTokenKey).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SavePendingRevokeTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        cancellationToken.ThrowIfCancellationRequested();
        await _backend.SetAsync(PendingRevokeTokenKey, token).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ClearPendingRevokeTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _backend.Remove(PendingRevokeTokenKey);
        return Task.CompletedTask;
    }
}
