using System.Buffers;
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

        if (!Curve25519Crypto.IsValidX25519PublicKey(decoded))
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
        Guid commandId,
        DateTimeOffset capturedAtUtc,
        SnapshotCaptureMode captureMode,
        string screenStatus,
        ReadOnlySpan<byte> screenJpegBytes,
        int? screenWidth,
        int? screenHeight,
        string webcamStatus,
        ReadOnlySpan<byte> webcamJpegBytes,
        int? webcamWidth,
        int? webcamHeight,
        ReadOnlySpan<byte> recipientPublicKey,
        Guid familyId,
        Guid desktopDeviceId,
        Guid recipientDeviceId,
        long commandExpiresUnixSeconds)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("Manifest CommandId is required.", nameof(commandId));
        ArgumentException.ThrowIfNullOrWhiteSpace(screenStatus);
        ArgumentException.ThrowIfNullOrWhiteSpace(webcamStatus);
        if (recipientPublicKey.Length != PublicKeySizeBytes)
            throw new ArgumentException("Recipient X25519 public key must be 32 bytes.", nameof(recipientPublicKey));
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (desktopDeviceId == Guid.Empty)
            throw new ArgumentException("DesktopDeviceId is required.", nameof(desktopDeviceId));
        if (recipientDeviceId == Guid.Empty)
            throw new ArgumentException("RecipientDeviceId is required.", nameof(recipientDeviceId));

        var estimatedBase64Bytes = (((screenJpegBytes.Length + webcamJpegBytes.Length + 2) / 3) * 4) + 512;
        using var pooledBuffer = new PooledZeroingBufferWriter(estimatedBase64Bytes);
        using (var writer = new Utf8JsonWriter(pooledBuffer))
        {
            writer.WriteStartObject();
            writer.WriteString("commandId", commandId);
            writer.WriteString("capturedAtUtc", capturedAtUtc);
            writer.WriteString(
                "captureMode",
                captureMode switch
                {
                    SnapshotCaptureMode.Screen => "screen",
                    SnapshotCaptureMode.Webcam => "webcam",
                    _ => "both",
                });
            writer.WriteString("screenStatus", screenStatus);
            if (!screenJpegBytes.IsEmpty)
                writer.WriteBase64String("screenJpegBase64", screenJpegBytes);
            if (screenWidth is { } sw)
                writer.WriteNumber("screenWidth", sw);
            if (screenHeight is { } sh)
                writer.WriteNumber("screenHeight", sh);

            writer.WriteString("webcamStatus", webcamStatus);
            if (!webcamJpegBytes.IsEmpty)
                writer.WriteBase64String("webcamJpegBase64", webcamJpegBytes);
            if (webcamWidth is { } ww)
                writer.WriteNumber("webcamWidth", ww);
            if (webcamHeight is { } wh)
                writer.WriteNumber("webcamHeight", wh);

            writer.WriteEndObject();
            writer.Flush();
        }

        return EncryptUtf8Plaintext(
            pooledBuffer.WrittenSpan,
            commandId,
            recipientPublicKey,
            familyId,
            desktopDeviceId,
            recipientDeviceId,
            commandExpiresUnixSeconds);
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

        byte[]? plaintext = null;
        try
        {
            plaintext = JsonSerializer.SerializeToUtf8Bytes(manifest, ApiJson.Options);
            return EncryptUtf8Plaintext(
                plaintext,
                manifest.CommandId,
                recipientPublicKey,
                familyId,
                desktopDeviceId,
                recipientDeviceId,
                commandExpiresUnixSeconds);
        }
        finally
        {
            if (plaintext is not null)
                CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] EncryptUtf8Plaintext(
        ReadOnlySpan<byte> plaintext,
        Guid commandId,
        ReadOnlySpan<byte> recipientPublicKey,
        Guid familyId,
        Guid desktopDeviceId,
        Guid recipientDeviceId,
        long commandExpiresUnixSeconds)
    {
        var ephemeralPrivate = RandomNumberGenerator.GetBytes(Curve25519Crypto.KeySizeBytes);
        byte[]? sharedSecret = null;
        byte[]? aesKey = null;

        try
        {
            var ephemeralPublic = Curve25519Crypto.GetX25519PublicKey(ephemeralPrivate);
            sharedSecret = Curve25519Crypto.ComputeX25519SharedSecret(ephemeralPrivate, recipientPublicKey);
            EnsureNonZeroSharedSecret(sharedSecret);

            aesKey = DeriveAes256Key(
                sharedSecret,
                commandId,
                familyId,
                desktopDeviceId,
                recipientDeviceId);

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
            var aad = BuildAad(commandId, commandExpiresUnixSeconds);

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

    /// <summary>
    /// Decrypts an E2EE snapshot envelope directly into raw JPEG <c>byte[]</c> buffers
    /// using <see cref="Utf8JsonReader.TryGetBytesFromBase64"/> over a pooled &amp; zeroed
    /// UTF-8 plaintext buffer, avoiding any UTF-16 Base64 <see cref="string"/> allocation
    /// on the Large Object Heap (<c>ADR-24 §3.4</c>, Issue #222).
    /// </summary>
    public static DecryptedSnapshotManifestBytes DecryptManifestToBytes(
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
        byte[]? pooledPlaintext = null;
        byte[]? screenJpegBytes = null;
        byte[]? webcamJpegBytes = null;
        var succeeded = false;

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

            pooledPlaintext = ArrayPool<byte>.Shared.Rent(ciphertext.Length);
            var plaintextSpan = pooledPlaintext.AsSpan(0, ciphertext.Length);
            var aad = BuildAad(commandId, commandExpiresUnixSeconds);

            using (var aesGcm = new AesGcm(aesKey, TagSizeBytes))
            {
                aesGcm.Decrypt(nonce, ciphertext, tag, plaintextSpan, aad);
            }

            var parsed = ParseManifestUtf8WithoutBase64Strings(
                plaintextSpan,
                out screenJpegBytes,
                out webcamJpegBytes);

            if (parsed.CommandId != commandId)
            {
                throw new CryptographicException("Decrypted snapshot manifest CommandId did not match envelope binding.");
            }

            succeeded = true;
            return parsed;
        }
        finally
        {
            if (!succeeded)
            {
                if (screenJpegBytes is not null)
                    CryptographicOperations.ZeroMemory(screenJpegBytes);
                if (webcamJpegBytes is not null)
                    CryptographicOperations.ZeroMemory(webcamJpegBytes);
            }

            if (sharedSecret is not null)
                CryptographicOperations.ZeroMemory(sharedSecret);
            if (aesKey is not null)
                CryptographicOperations.ZeroMemory(aesKey);
            if (pooledPlaintext is not null)
            {
                CryptographicOperations.ZeroMemory(pooledPlaintext.AsSpan(0, ciphertext.Length));
                ArrayPool<byte>.Shared.Return(pooledPlaintext);
            }
        }
    }

    private static DecryptedSnapshotManifestBytes ParseManifestUtf8WithoutBase64Strings(
        ReadOnlySpan<byte> utf8Json,
        out byte[]? screenJpegBytes,
        out byte[]? webcamJpegBytes)
    {
        screenJpegBytes = null;
        webcamJpegBytes = null;

        Guid? parsedCommandId = null;
        DateTimeOffset? capturedAtUtc = null;
        var captureMode = SnapshotCaptureMode.Both;
        string? screenStatus = null;
        int? screenWidth = null;
        int? screenHeight = null;
        string? webcamStatus = null;
        int? webcamWidth = null;
        int? webcamHeight = null;

        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                throw new CryptographicException("Decrypted snapshot manifest is not a JSON object.");
            }

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    break;
                }

                if (reader.TokenType != JsonTokenType.PropertyName)
                {
                    throw new CryptographicException("Invalid JSON token in decrypted snapshot manifest.");
                }

                if (reader.ValueTextEquals("commandId"u8))
                {
                    reader.Read();
                    parsedCommandId = reader.GetGuid();
                }
                else if (reader.ValueTextEquals("capturedAtUtc"u8))
                {
                    reader.Read();
                    capturedAtUtc = reader.GetDateTimeOffset();
                }
                else if (reader.ValueTextEquals("captureMode"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        if (reader.ValueTextEquals("screen"u8) || reader.ValueTextEquals("Screen"u8))
                            captureMode = SnapshotCaptureMode.Screen;
                        else if (reader.ValueTextEquals("webcam"u8) || reader.ValueTextEquals("Webcam"u8))
                            captureMode = SnapshotCaptureMode.Webcam;
                        else
                            captureMode = SnapshotCaptureMode.Both;
                    }
                    else if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var enumInt)
                        && Enum.IsDefined(typeof(SnapshotCaptureMode), enumInt))
                    {
                        captureMode = (SnapshotCaptureMode)enumInt;
                    }
                }
                else if (reader.ValueTextEquals("screenStatus"u8))
                {
                    reader.Read();
                    screenStatus = reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
                }
                else if (reader.ValueTextEquals("screenJpegBase64"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        if (!reader.TryGetBytesFromBase64(out var decoded))
                        {
                            throw new CryptographicException("Invalid screenJpegBase64 in decrypted snapshot manifest.");
                        }

                        screenJpegBytes = decoded.Length > 0 ? decoded : null;
                    }
                }
                else if (reader.ValueTextEquals("screenWidth"u8))
                {
                    reader.Read();
                    screenWidth = reader.TokenType == JsonTokenType.Null ? null : reader.GetInt32();
                }
                else if (reader.ValueTextEquals("screenHeight"u8))
                {
                    reader.Read();
                    screenHeight = reader.TokenType == JsonTokenType.Null ? null : reader.GetInt32();
                }
                else if (reader.ValueTextEquals("webcamStatus"u8))
                {
                    reader.Read();
                    webcamStatus = reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
                }
                else if (reader.ValueTextEquals("webcamJpegBase64"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        if (!reader.TryGetBytesFromBase64(out var decoded))
                        {
                            throw new CryptographicException("Invalid webcamJpegBase64 in decrypted snapshot manifest.");
                        }

                        webcamJpegBytes = decoded.Length > 0 ? decoded : null;
                    }
                }
                else if (reader.ValueTextEquals("webcamWidth"u8))
                {
                    reader.Read();
                    webcamWidth = reader.TokenType == JsonTokenType.Null ? null : reader.GetInt32();
                }
                else if (reader.ValueTextEquals("webcamHeight"u8))
                {
                    reader.Read();
                    webcamHeight = reader.TokenType == JsonTokenType.Null ? null : reader.GetInt32();
                }
                else
                {
                    reader.Read();
                    reader.Skip();
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            throw new CryptographicException("Malformed JSON in decrypted snapshot manifest.", ex);
        }

        if (parsedCommandId is not { } validCommandId || validCommandId == Guid.Empty)
        {
            throw new CryptographicException("Missing commandId in decrypted snapshot manifest.");
        }

        return new DecryptedSnapshotManifestBytes(
            validCommandId,
            capturedAtUtc ?? DateTimeOffset.UtcNow,
            captureMode,
            string.IsNullOrWhiteSpace(screenStatus) ? SnapshotPartStatuses.NotRequested : screenStatus,
            screenJpegBytes,
            screenWidth,
            screenHeight,
            string.IsNullOrWhiteSpace(webcamStatus) ? SnapshotPartStatuses.NotRequested : webcamStatus,
            webcamJpegBytes,
            webcamWidth,
            webcamHeight);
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

    private sealed class PooledZeroingBufferWriter : IBufferWriter<byte>, IDisposable
    {
        private byte[]? _buffer;
        private int _written;

        public PooledZeroingBufferWriter(int initialCapacity)
        {
            _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(1024, initialCapacity));
        }

        public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _written);

        public void Advance(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (_buffer is null || _written > _buffer.Length - count)
                throw new InvalidOperationException("Cannot advance past the end of the pooled buffer.");

            _written += count;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return _buffer.AsMemory(_written);
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return _buffer.AsSpan(_written);
        }

        private void EnsureCapacity(int sizeHint)
        {
            ObjectDisposedException.ThrowIf(_buffer is null, this);
            var required = Math.Max(sizeHint, 256);
            if (_buffer.Length - _written >= required)
                return;

            var nextCapacity = Math.Max(_buffer.Length * 2, _written + required);
            var next = ArrayPool<byte>.Shared.Rent(nextCapacity);
            _buffer.AsSpan(0, _written).CopyTo(next);
            CryptographicOperations.ZeroMemory(_buffer.AsSpan(0, _written));
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = next;
        }

        public void Dispose()
        {
            var buffer = _buffer;
            if (buffer is null)
                return;

            _buffer = null;
            CryptographicOperations.ZeroMemory(buffer.AsSpan(0, _written));
            _written = 0;
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
