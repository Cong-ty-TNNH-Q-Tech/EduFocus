using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Crypto;
using EduFocus.Cloud.Contracts.Json;

namespace EduFocus.Cloud.Contracts.Snapshots;

/// <summary>
/// Zero-knowledge end-to-end encrypted snapshot envelope (<c>ADR-24 §3.1</c>).
/// <para>
/// Wire format:
/// <c>[Version: 1B = 0x01][EphemeralX25519Pub: 32B][Nonce: 12B][Tag: 16B][Ciphertext: N Bytes]</c>
/// </para>
/// <para>
/// Uses an ephemeral X25519 keypair per snapshot command (Forward Secrecy),
/// HKDF-SHA256 bound to <c>CommandId | FamilyId | DesktopDeviceId | RecipientDeviceId</c>,
/// and AES-256-GCM with AAD bound to <c>CommandId | ExpiresAtUnixSeconds</c>.
/// All transient secret and plaintext buffers are zeroed via
/// <see cref="CryptographicOperations.ZeroMemory"/>.
/// </para>
/// </summary>
public static class SnapshotEnvelopeCrypto
{
    public const byte CurrentEnvelopeVersion = 0x01;
    public const string AlgorithmId = "X25519-HKDF-SHA256-AES256GCM";

    public const int VersionSizeBytes = 1;
    public const int PublicKeySizeBytes = Curve25519Crypto.KeySizeBytes; // 32
    public const int NonceSizeBytes = 12;
    public const int TagSizeBytes = 16;
    public const int HeaderSizeBytes = VersionSizeBytes + PublicKeySizeBytes + NonceSizeBytes + TagSizeBytes; // 61
    public const int MinEnvelopeBytes = HeaderSizeBytes + 1; // 62
    public const int MaxEnvelopeBytes = 512 * 1024; // 524,288 bytes (512 KB hard cap)

    public static (byte[] PrivateKey, byte[] PublicKey) GenerateX25519KeyPair()
    {
        var privateKey = RandomNumberGenerator.GetBytes(Curve25519Crypto.KeySizeBytes);
        var publicKey = Curve25519Crypto.GetX25519PublicKey(privateKey);
        return (privateKey, publicKey);
    }

    public static byte[] DeriveX25519PublicKey(ReadOnlySpan<byte> privateKey)
    {
        if (privateKey.Length != PublicKeySizeBytes)
            throw new ArgumentException("X25519 private key must be 32 bytes.", nameof(privateKey));

        return Curve25519Crypto.GetX25519PublicKey(privateKey);
    }

    public static bool TryValidateX25519PublicKeyBase64(string? publicKeyBase64, out byte[] publicKey)
    {
        publicKey = [];
        if (string.IsNullOrWhiteSpace(publicKeyBase64))
            return false;

        var trimmed = publicKeyBase64.Trim();
        if (trimmed.Length > 64)
            return false;

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(trimmed);
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length != PublicKeySizeBytes)
            return false;

        // Reject all-zero low-order public key
        byte acc = 0;
        for (var i = 0; i < decoded.Length; i++)
            acc |= decoded[i];

        if (acc == 0)
            return false;

        publicKey = decoded;
        return true;
    }

    public static string ComputeKeyFingerprintSha256(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != PublicKeySizeBytes)
            throw new ArgumentException("X25519 public key must be 32 bytes.", nameof(publicKey));

        var hash = SHA256.HashData(publicKey);
        return Convert.ToHexString(hash);
    }

    public static byte[] EncryptManifest(
        SnapshotPayloadManifestDto manifest,
        ReadOnlySpan<byte> recipientPublicKey,
        Guid familyId,
        Guid desktopDeviceId,
        Guid recipientDeviceId,
        long commandExpiresUnixSeconds)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.CommandId == Guid.Empty)
            throw new ArgumentException("Manifest CommandId is required.", nameof(manifest));
        if (recipientPublicKey.Length != PublicKeySizeBytes)
            throw new ArgumentException("Recipient X25519 public key must be 32 bytes.", nameof(recipientPublicKey));
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (desktopDeviceId == Guid.Empty)
            throw new ArgumentException("DesktopDeviceId is required.", nameof(desktopDeviceId));
        if (recipientDeviceId == Guid.Empty)
            throw new ArgumentException("RecipientDeviceId is required.", nameof(recipientDeviceId));

        var ephemeralPrivate = RandomNumberGenerator.GetBytes(Curve25519Crypto.KeySizeBytes);
        byte[]? sharedSecret = null;
        byte[]? aesKey = null;
        byte[]? plaintext = null;

        try
        {
            var ephemeralPublic = Curve25519Crypto.GetX25519PublicKey(ephemeralPrivate);
            sharedSecret = Curve25519Crypto.ComputeX25519SharedSecret(ephemeralPrivate, recipientPublicKey);
            EnsureNonZeroSharedSecret(sharedSecret);

            aesKey = DeriveAes256Key(
                sharedSecret,
                manifest.CommandId,
                familyId,
                desktopDeviceId,
                recipientDeviceId);

            plaintext = JsonSerializer.SerializeToUtf8Bytes(manifest, ApiJson.Options);
            var totalLength = HeaderSizeBytes + plaintext.Length;
            if (totalLength > MaxEnvelopeBytes)
            {
                throw new InvalidOperationException(
                    $"Encrypted snapshot envelope ({totalLength} bytes) exceeds the 512 KB hard cap.");
            }

            var envelope = new byte[totalLength];
            envelope[0] = CurrentEnvelopeVersion;
            ephemeralPublic.AsSpan().CopyTo(envelope.AsSpan(1, PublicKeySizeBytes));

            var nonceSpan = envelope.AsSpan(1 + PublicKeySizeBytes, NonceSizeBytes);
            RandomNumberGenerator.Fill(nonceSpan);

            var tagSpan = envelope.AsSpan(1 + PublicKeySizeBytes + NonceSizeBytes, TagSizeBytes);
            var ciphertextSpan = envelope.AsSpan(HeaderSizeBytes, plaintext.Length);
            var aad = BuildAad(manifest.CommandId, commandExpiresUnixSeconds);

            using var aesGcm = new AesGcm(aesKey, TagSizeBytes);
            aesGcm.Encrypt(nonceSpan, plaintext, ciphertextSpan, tagSpan, aad);

            return envelope;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ephemeralPrivate);
            if (sharedSecret is not null)
                CryptographicOperations.ZeroMemory(sharedSecret);
            if (aesKey is not null)
                CryptographicOperations.ZeroMemory(aesKey);
            if (plaintext is not null)
                CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static SnapshotPayloadManifestDto DecryptManifest(
        ReadOnlySpan<byte> envelope,
        ReadOnlySpan<byte> recipientPrivateKey,
        Guid commandId,
        Guid familyId,
        Guid desktopDeviceId,
        Guid recipientDeviceId,
        long commandExpiresUnixSeconds)
    {
        if (envelope.Length < MinEnvelopeBytes || envelope.Length > MaxEnvelopeBytes)
        {
            throw new CryptographicException("Snapshot envelope byte length is out of bounds.");
        }

        if (envelope[0] != CurrentEnvelopeVersion)
        {
            throw new CryptographicException($"Unsupported snapshot envelope version: 0x{envelope[0]:X2}.");
        }

        if (recipientPrivateKey.Length != Curve25519Crypto.KeySizeBytes)
            throw new ArgumentException("Recipient X25519 private key must be 32 bytes.", nameof(recipientPrivateKey));
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(commandId));
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (desktopDeviceId == Guid.Empty)
            throw new ArgumentException("DesktopDeviceId is required.", nameof(desktopDeviceId));
        if (recipientDeviceId == Guid.Empty)
            throw new ArgumentException("RecipientDeviceId is required.", nameof(recipientDeviceId));

        var ephemeralPublic = envelope.Slice(1, PublicKeySizeBytes);
        var nonce = envelope.Slice(1 + PublicKeySizeBytes, NonceSizeBytes);
        var tag = envelope.Slice(1 + PublicKeySizeBytes + NonceSizeBytes, TagSizeBytes);
        var ciphertext = envelope.Slice(HeaderSizeBytes);

        byte[]? sharedSecret = null;
        byte[]? aesKey = null;
        byte[]? plaintext = null;

        try
        {
            sharedSecret = Curve25519Crypto.ComputeX25519SharedSecret(recipientPrivateKey, ephemeralPublic);
            EnsureNonZeroSharedSecret(sharedSecret);

            aesKey = DeriveAes256Key(
                sharedSecret,
                commandId,
                familyId,
                desktopDeviceId,
                recipientDeviceId);

            plaintext = new byte[ciphertext.Length];
            var aad = BuildAad(commandId, commandExpiresUnixSeconds);

            using var aesGcm = new AesGcm(aesKey, TagSizeBytes);
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);

            var manifest = JsonSerializer.Deserialize<SnapshotPayloadManifestDto>(plaintext, ApiJson.Options)
                ?? throw new CryptographicException("Decrypted snapshot manifest was null.");

            if (manifest.CommandId != commandId)
            {
                throw new CryptographicException("Decrypted snapshot manifest CommandId did not match envelope binding.");
            }

            return manifest;
        }
        finally
        {
            if (sharedSecret is not null)
                CryptographicOperations.ZeroMemory(sharedSecret);
            if (aesKey is not null)
                CryptographicOperations.ZeroMemory(aesKey);
            if (plaintext is not null)
                CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] DeriveAes256Key(
        ReadOnlySpan<byte> sharedSecret,
        Guid commandId,
        Guid familyId,
        Guid desktopDeviceId,
        Guid recipientDeviceId)
    {
        var salt = commandId.ToByteArray();
        var info = Encoding.UTF8.GetBytes(
            $"EduFocus.Snapshot.v1|{familyId:D}|{desktopDeviceId:D}|{recipientDeviceId:D}");
        var derivedKey = new byte[32];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, derivedKey, salt, info);
        return derivedKey;
    }

    private static byte[] BuildAad(Guid commandId, long commandExpiresUnixSeconds) =>
        Encoding.UTF8.GetBytes($"{commandId:D}|{commandExpiresUnixSeconds}");

    private static void EnsureNonZeroSharedSecret(ReadOnlySpan<byte> sharedSecret)
    {
        byte acc = 0;
        for (var i = 0; i < sharedSecret.Length; i++)
            acc |= sharedSecret[i];

        if (acc == 0)
            throw new CryptographicException("Rejected low-order X25519 public key producing an all-zero shared secret.");
    }
}
