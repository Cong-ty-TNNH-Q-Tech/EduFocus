using System.Security.Cryptography;
using Android.Security.Keystore;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Core.Snapshots;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace EduFocus.Parent.App.Platforms.Android;

/// <summary>
/// Hardware-backed <c>AndroidKeyStore</c> wrapper for the parent phone's 32-byte
/// X25519 live-snapshot private key (<c>ADR-24 §3.1</c>). The raw X25519 private key
/// is encrypted with a non-exportable 256-bit <c>AES/GCM/NoPadding</c> key inside
/// <c>AndroidKeyStore</c> and unwrapped into managed RAM strictly for the duration
/// of <see cref="WithPrivateKeyAsync{TResult}"/>, then zeroed immediately.
/// </summary>
public sealed class AndroidSnapshotKeyStore : ISnapshotKeyStore
{
    private const string KeyStoreProvider = "AndroidKeyStore";
    private const string KeyAlias = "edufocus_snapshot_x25519_wrap_v1";
    private const string AesTransformation = "AES/GCM/NoPadding";
    private const int GcmTagBits = 128;

    private const string WrappedPrivateKeySetting = "snapshot.x25519.wrapped";
    private const string WrapIvSetting = "snapshot.x25519.iv";
    private const string PublicKeySetting = "snapshot.x25519.pub";

    private readonly IKeyValueStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AndroidSnapshotKeyStore(IKeyValueStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<string> EnsurePublicKeyBase64Async(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return EnsureProvisionedLocked();
        }
        catch (Exception ex) when (ex is not CryptographicException and not OperationCanceledException)
        {
            throw new CryptographicException("Failed to provision hardware-backed X25519 snapshot key.", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> GetShortFingerprintAsync(CancellationToken cancellationToken = default)
    {
        var pubBase64 = await EnsurePublicKeyBase64Async(cancellationToken).ConfigureAwait(false);
        var pubBytes = Convert.FromBase64String(pubBase64);
        var fullHex = SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(pubBytes);
        return fullHex[..12].ToUpperInvariant();
    }

    public async Task<TResult> WithPrivateKeyAsync<TResult>(
        Func<ReadOnlyMemory<byte>, TResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        byte[]? unwrappedPrivateKey = null;
        try
        {
            _ = EnsureProvisionedLocked();
            unwrappedPrivateKey = UnwrapPrivateKeyLocked();
            return operation(unwrappedPrivateKey);
        }
        catch (Exception ex) when (ex is not CryptographicException and not OperationCanceledException)
        {
            throw new CryptographicException("Failed to unwrap hardware-backed X25519 snapshot key.", ex);
        }
        finally
        {
            if (unwrappedPrivateKey is not null)
                CryptographicOperations.ZeroMemory(unwrappedPrivateKey);
            _gate.Release();
        }
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _store.Remove(WrappedPrivateKeySetting);
            _store.Remove(WrapIvSetting);
            _store.Remove(PublicKeySetting);

            try
            {
                var ks = KeyStore.GetInstance(KeyStoreProvider);
                if (ks is not null)
                {
                    ks.Load(null);
                    if (ks.ContainsAlias(KeyAlias))
                        ks.DeleteEntry(KeyAlias);
                }
            }
            catch
            {
                // Best-effort keystore alias cleanup on unlink.
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private string EnsureProvisionedLocked()
    {
        var existingPub = _store.Get(PublicKeySetting);
        var existingWrapped = _store.Get(WrappedPrivateKeySetting);
        var existingIv = _store.Get(WrapIvSetting);

        var ks = KeyStore.GetInstance(KeyStoreProvider)
            ?? throw new CryptographicException("AndroidKeyStore is unavailable on this device.");
        ks.Load(null);

        if (!string.IsNullOrWhiteSpace(existingPub)
            && !string.IsNullOrWhiteSpace(existingWrapped)
            && !string.IsNullOrWhiteSpace(existingIv)
            && ks.ContainsAlias(KeyAlias)
            && SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(existingPub, out var expectedPubBytes)
            && TryVerifyExistingKeyPairLocked(expectedPubBytes))
        {
            return existingPub.Trim();
        }

        // Generate or rotate hardware-backed AES-256-GCM wrapping key + fresh X25519 keypair.
        if (ks.ContainsAlias(KeyAlias))
            ks.DeleteEntry(KeyAlias);

        var keyGenerator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, KeyStoreProvider)
            ?? throw new CryptographicException("Could not create AndroidKeyStore AES KeyGenerator.");

        var spec = new KeyGenParameterSpec.Builder(
                KeyAlias,
                KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
            .SetKeySize(256)
            .SetRandomizedEncryptionRequired(true)
            .Build();

        keyGenerator.Init(spec);
        var secretKey = keyGenerator.GenerateKey()
            ?? throw new CryptographicException("AndroidKeyStore failed to generate AES-256 wrapping key.");

        var (rawPrivateKey, rawPublicKey) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        try
        {
            using var cipher = Cipher.GetInstance(AesTransformation)
                ?? throw new CryptographicException("AES/GCM/NoPadding cipher unavailable.");
            cipher.Init(Javax.Crypto.CipherMode.EncryptMode, secretKey);
            var wrappedBytes = cipher.DoFinal(rawPrivateKey)
                ?? throw new CryptographicException("Wrapping X25519 private key returned null.");
            var ivBytes = cipher.GetIV()
                ?? throw new CryptographicException("Wrapping X25519 private key returned null IV.");

            var pubBase64 = Convert.ToBase64String(rawPublicKey);
            _store.Set(WrappedPrivateKeySetting, Convert.ToBase64String(wrappedBytes));
            _store.Set(WrapIvSetting, Convert.ToBase64String(ivBytes));
            _store.Set(PublicKeySetting, pubBase64);
            return pubBase64;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawPrivateKey);
        }
    }

    private byte[] UnwrapPrivateKeyLocked()
    {
        var wrappedBase64 = _store.Get(WrappedPrivateKeySetting);
        var ivBase64 = _store.Get(WrapIvSetting);
        if (string.IsNullOrWhiteSpace(wrappedBase64) || string.IsNullOrWhiteSpace(ivBase64))
            throw new CryptographicException("Wrapped X25519 key material is missing.");

        var ks = KeyStore.GetInstance(KeyStoreProvider)
            ?? throw new CryptographicException("AndroidKeyStore is unavailable.");
        ks.Load(null);

        var key = ks.GetKey(KeyAlias, null)
            ?? throw new CryptographicException("AndroidKeyStore wrapping key alias is missing.");

        var wrappedBytes = Convert.FromBase64String(wrappedBase64);
        var ivBytes = Convert.FromBase64String(ivBase64);

        using var cipher = Cipher.GetInstance(AesTransformation)
            ?? throw new CryptographicException("AES/GCM/NoPadding cipher unavailable.");
        using var gcmSpec = new GCMParameterSpec(GcmTagBits, ivBytes);
        cipher.Init(Javax.Crypto.CipherMode.DecryptMode, key, gcmSpec);

        var unwrapped = cipher.DoFinal(wrappedBytes)
            ?? throw new CryptographicException("Unwrapping X25519 private key returned null.");
        if (unwrapped.Length != SnapshotEnvelopeCrypto.PublicKeySizeBytes)
        {
            CryptographicOperations.ZeroMemory(unwrapped);
            throw new CryptographicException("Unwrapped X25519 private key length was invalid.");
        }

        return unwrapped;
    }

    private bool TryVerifyExistingKeyPairLocked(byte[] expectedPublicKey)
    {
        byte[]? unwrapped = null;
        try
        {
            unwrapped = UnwrapPrivateKeyLocked();
            var derivedPublic = SnapshotEnvelopeCrypto.DeriveX25519PublicKey(unwrapped);
            return CryptographicOperations.FixedTimeEquals(derivedPublic, expectedPublicKey);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (unwrapped is not null)
                CryptographicOperations.ZeroMemory(unwrapped);
        }
    }
}
