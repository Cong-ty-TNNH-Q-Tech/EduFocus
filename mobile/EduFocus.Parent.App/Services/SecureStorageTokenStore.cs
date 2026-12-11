using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.App.Services;

public sealed class SecureStorageTokenStore() : SecretBackendTokenStore(new MauiSecureStorageBackend())
{
    private sealed class MauiSecureStorageBackend : ISecureKeyValueBackend
    {
        public Task<string?> GetAsync(string key) =>
            SecureStorage.Default.GetAsync(key);

        public Task SetAsync(string key, string value) =>
            SecureStorage.Default.SetAsync(key, value);

        public bool Remove(string key) =>
            SecureStorage.Default.Remove(key);
    }
}
