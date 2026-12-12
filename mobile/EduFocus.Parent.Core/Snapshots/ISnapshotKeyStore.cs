using System.Security.Cryptography;
using EduFocus.Cloud.Contracts.Snapshots;

namespace EduFocus.Parent.Core.Snapshots;

/// <summary>
/// Manages the parent phone's 32-byte X25519 keypair used to decrypt Zero-Knowledge
/// E2EE live snapshots (<c>ADR-24 §3.1</c>). On Android, the private key is wrapped
/// by a hardware-backed <c>AndroidKeyStore</c> AES-256-GCM key and unwrapped into
/// RAM strictly for the duration of <see cref="WithPrivateKeyAsync{TResult}"/>.
/// </summary>
public interface ISnapshotKeyStore
{
    Task<string> EnsurePublicKeyBase64Async(CancellationToken cancellationToken = default);

    Task<string> GetShortFingerprintAsync(CancellationToken cancellationToken = default);

    Task<TResult> WithPrivateKeyAsync<TResult>(
        Func<ReadOnlyMemory<byte>, TResult> operation,
        CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory <see cref="ISnapshotKeyStore"/> for automated unit tests and
/// non-Android test hosts. Zeroes every transient and stored secret buffer.
/// </summary>
public sealed class InMemorySnapshotKeyStore : ISnapshotKeyStore
{
    private readonly object _gate = new();
    private byte[]? _privateKey;
    private byte[]? _publicKey;

    public InMemorySnapshotKeyStore((byte[] PrivateKey, byte[] PublicKey)? seededKeyPair = null)
    {
        if (seededKeyPair is { } pair)
        {
            _privateKey = pair.PrivateKey.ToArray();
            _publicKey = pair.PublicKey.ToArray();
        }
    }

    public Task<string> EnsurePublicKeyBase64Async(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            EnsureGeneratedLocked();
            return Task.FromResult(Convert.ToBase64String(_publicKey!));
        }
    }

    public Task<string> GetShortFingerprintAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            EnsureGeneratedLocked();
            var full = SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(_publicKey!);
            return Task.FromResult(full[..12].ToUpperInvariant());
        }
    }

    public Task<TResult> WithPrivateKeyAsync<TResult>(
        Func<ReadOnlyMemory<byte>, TResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        byte[] transientCopy;
        lock (_gate)
        {
            EnsureGeneratedLocked();
            transientCopy = _privateKey!.ToArray();
        }

        try
        {
            return Task.FromResult(operation(transientCopy));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(transientCopy);
        }
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_privateKey is not null)
                CryptographicOperations.ZeroMemory(_privateKey);
            _privateKey = null;
            _publicKey = null;
        }

        return Task.CompletedTask;
    }

    private void EnsureGeneratedLocked()
    {
        if (_privateKey is not null && _publicKey is not null)
            return;

        var (priv, pub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        _privateKey = priv;
        _publicKey = pub;
    }
}
