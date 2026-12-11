using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.App.Services;

public sealed class SecureStorageTokenStore : ITokenStore
{
    private const string TokenKey = "edufocus.parent.mobile_token";
    private const string PendingRevokeTokenKey = "edufocus.parent.pending_revoke_token";

    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
        SecureStorage.Default.GetAsync(TokenKey);

    public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default) =>
        SecureStorage.Default.SetAsync(TokenKey, token);

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(TokenKey);
        return Task.CompletedTask;
    }

    public Task<string?> GetPendingRevokeTokenAsync(CancellationToken cancellationToken = default) =>
        SecureStorage.Default.GetAsync(PendingRevokeTokenKey);

    public Task SavePendingRevokeTokenAsync(string token, CancellationToken cancellationToken = default) =>
        SecureStorage.Default.SetAsync(PendingRevokeTokenKey, token);

    public Task ClearPendingRevokeTokenAsync(CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(PendingRevokeTokenKey);
        return Task.CompletedTask;
    }
}
