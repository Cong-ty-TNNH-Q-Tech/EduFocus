using System.Security.Cryptography;
using EduFocus.Cloud.Contracts.Snapshots;

namespace EduFocus.Cloud.Tests.Snapshots;

public sealed class SnapshotEnvelopeCryptoTests
{
    [Fact]
    public void EncryptManifest_and_DecryptManifest_roundtrip_with_forward_secrecy_and_reject_tampering()
    {
        var (recipientPrivate, recipientPublic) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        var (wrongPrivate, _) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();

        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var mobileId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.Zero);
        var expiresUnix = now.AddSeconds(60).ToUnixTimeSeconds();

        var fakeScreenJpeg = Convert.ToBase64String(RandomNumberGenerator.GetBytes(2048));
        var fakeWebcamJpeg = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1024));

        var manifest = new SnapshotPayloadManifestDto(
            CommandId: commandId,
            CapturedAtUtc: now,
            CaptureMode: SnapshotCaptureMode.Both,
            ScreenStatus: SnapshotPartStatuses.Ok,
            ScreenJpegBase64: fakeScreenJpeg,
            ScreenWidth: 1280,
            ScreenHeight: 720,
            WebcamStatus: SnapshotPartStatuses.Ok,
            WebcamJpegBase64: fakeWebcamJpeg,
            WebcamWidth: 640,
            WebcamHeight: 480);

        var envelope1 = SnapshotEnvelopeCrypto.EncryptManifest(
            manifest,
            recipientPublic,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        var envelope2 = SnapshotEnvelopeCrypto.EncryptManifest(
            manifest,
            recipientPublic,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        Assert.Equal(SnapshotEnvelopeCrypto.CurrentEnvelopeVersion, envelope1[0]);
        // Forward Secrecy: two encryptions produce different ephemeral public keys [1..33]
        Assert.False(envelope1.AsSpan(1, 32).SequenceEqual(envelope2.AsSpan(1, 32)));

        var decrypted = SnapshotEnvelopeCrypto.DecryptManifest(
            envelope1,
            recipientPrivate,
            commandId,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        Assert.Equal(commandId, decrypted.CommandId);
        Assert.Equal(SnapshotCaptureMode.Both, decrypted.CaptureMode);
        Assert.Equal(fakeScreenJpeg, decrypted.ScreenJpegBase64);
        Assert.Equal(fakeWebcamJpeg, decrypted.WebcamJpegBase64);

        // Wrong recipient private key -> fails authentication tag check
        Assert.ThrowsAny<CryptographicException>(() =>
            SnapshotEnvelopeCrypto.DecryptManifest(
                envelope1,
                wrongPrivate,
                commandId,
                familyId,
                desktopId,
                mobileId,
                expiresUnix));

        // Mismatched AAD expiry or device ID -> fails authentication tag check
        Assert.ThrowsAny<CryptographicException>(() =>
            SnapshotEnvelopeCrypto.DecryptManifest(
                envelope1,
                recipientPrivate,
                commandId,
                familyId,
                desktopId,
                mobileId,
                expiresUnix + 1));

        Assert.ThrowsAny<CryptographicException>(() =>
            SnapshotEnvelopeCrypto.DecryptManifest(
                envelope1,
                recipientPrivate,
                commandId,
                familyId,
                desktopId,
                Guid.NewGuid(),
                expiresUnix));

        // 1-bit flip in ciphertext -> fails AES-GCM authentication
        var tampered = envelope1.ToArray();
        tampered[^1] ^= 0x01;
        Assert.ThrowsAny<CryptographicException>(() =>
            SnapshotEnvelopeCrypto.DecryptManifest(
                tampered,
                recipientPrivate,
                commandId,
                familyId,
                desktopId,
                mobileId,
                expiresUnix));

        // All-zero and non-zero RFC 7748 low-order X25519 torsion points MUST be rejected by validator!
        byte[][] lowOrderVectors =
        [
            new byte[32],
            Convert.FromHexString("0000000000000000000000000000000000000000000000000000000000000080"),
            Convert.FromHexString("0100000000000000000000000000000000000000000000000000000000000000"),
            Convert.FromHexString("e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800"),
            Convert.FromHexString("5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157"),
            Convert.FromHexString("ecffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f"), // p - 1
            Convert.FromHexString("edffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f"), // p
            Convert.FromHexString("eeffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f"), // p + 1
        ];
        foreach (var badPoint in lowOrderVectors)
        {
            Assert.False(SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(
                Convert.ToBase64String(badPoint),
                out _));
        }

        Assert.True(SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(
            Convert.ToBase64String(recipientPublic),
            out _));
    }

    [Fact]
    public void EncryptManifest_raw_bytes_overload_roundtrips_large_jpegs_and_omits_empty_parts()
    {
        var (recipientPrivate, recipientPublic) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var mobileId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 12, 11, 30, 0, TimeSpan.Zero);
        var expiresUnix = now.AddSeconds(60).ToUnixTimeSeconds();

        var largeScreenJpeg = RandomNumberGenerator.GetBytes(96 * 1024);
        var largeWebcamJpeg = RandomNumberGenerator.GetBytes(48 * 1024);

        var bothEnvelope = SnapshotEnvelopeCrypto.EncryptManifest(
            commandId,
            now,
            SnapshotCaptureMode.Both,
            SnapshotPartStatuses.Ok,
            largeScreenJpeg,
            1280,
            720,
            SnapshotPartStatuses.Ok,
            largeWebcamJpeg,
            640,
            480,
            recipientPublic,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        var decryptedBoth = SnapshotEnvelopeCrypto.DecryptManifest(
            bothEnvelope,
            recipientPrivate,
            commandId,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        Assert.Equal(commandId, decryptedBoth.CommandId);
        Assert.Equal(now, decryptedBoth.CapturedAtUtc);
        Assert.Equal(SnapshotCaptureMode.Both, decryptedBoth.CaptureMode);
        Assert.Equal(1280, decryptedBoth.ScreenWidth);
        Assert.Equal(720, decryptedBoth.ScreenHeight);
        Assert.Equal(640, decryptedBoth.WebcamWidth);
        Assert.Equal(480, decryptedBoth.WebcamHeight);
        Assert.Equal(largeScreenJpeg, Convert.FromBase64String(decryptedBoth.ScreenJpegBase64!));
        Assert.Equal(largeWebcamJpeg, Convert.FromBase64String(decryptedBoth.WebcamJpegBase64!));

        var screenOnlyId = Guid.NewGuid();
        var screenOnlyEnvelope = SnapshotEnvelopeCrypto.EncryptManifest(
            screenOnlyId,
            now,
            SnapshotCaptureMode.Screen,
            SnapshotPartStatuses.Ok,
            largeScreenJpeg,
            1280,
            720,
            SnapshotPartStatuses.NotRequested,
            ReadOnlySpan<byte>.Empty,
            null,
            null,
            recipientPublic,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        var decryptedScreenOnly = SnapshotEnvelopeCrypto.DecryptManifest(
            screenOnlyEnvelope,
            recipientPrivate,
            screenOnlyId,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        Assert.Equal(SnapshotCaptureMode.Screen, decryptedScreenOnly.CaptureMode);
        Assert.NotNull(decryptedScreenOnly.ScreenJpegBase64);
        Assert.Null(decryptedScreenOnly.WebcamJpegBase64);
        Assert.Null(decryptedScreenOnly.WebcamWidth);
        Assert.Null(decryptedScreenOnly.WebcamHeight);
        Assert.Equal(SnapshotPartStatuses.NotRequested, decryptedScreenOnly.WebcamStatus);
    }

    [Fact]
    public void DecryptManifestToBytes_decodes_large_jpegs_without_Base64_strings_and_rejects_tampering()
    {
        var (recipientPrivate, recipientPublic) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var mobileId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 13, 8, 15, 0, TimeSpan.Zero);
        var expiresUnix = now.AddSeconds(60).ToUnixTimeSeconds();

        var largeScreenJpeg = RandomNumberGenerator.GetBytes(112 * 1024);
        var largeWebcamJpeg = RandomNumberGenerator.GetBytes(56 * 1024);

        var envelope = SnapshotEnvelopeCrypto.EncryptManifest(
            commandId,
            now,
            SnapshotCaptureMode.Both,
            SnapshotPartStatuses.Ok,
            largeScreenJpeg,
            1920,
            1080,
            SnapshotPartStatuses.Ok,
            largeWebcamJpeg,
            1280,
            720,
            recipientPublic,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        var decrypted = SnapshotEnvelopeCrypto.DecryptManifestToBytes(
            envelope,
            recipientPrivate,
            commandId,
            familyId,
            desktopId,
            mobileId,
            expiresUnix);

        Assert.Equal(commandId, decrypted.CommandId);
        Assert.Equal(now, decrypted.CapturedAtUtc);
        Assert.Equal(SnapshotCaptureMode.Both, decrypted.CaptureMode);
        Assert.Equal(SnapshotPartStatuses.Ok, decrypted.ScreenStatus);
        Assert.Equal(1920, decrypted.ScreenWidth);
        Assert.Equal(1080, decrypted.ScreenHeight);
        Assert.Equal(largeScreenJpeg, decrypted.ScreenJpegBytes);
        Assert.Equal(SnapshotPartStatuses.Ok, decrypted.WebcamStatus);
        Assert.Equal(1280, decrypted.WebcamWidth);
        Assert.Equal(720, decrypted.WebcamHeight);
        Assert.Equal(largeWebcamJpeg, decrypted.WebcamJpegBytes);

        // Zeroing the returned buffers overwrites every byte cleanly in place:
        CryptographicOperations.ZeroMemory(decrypted.ScreenJpegBytes);
        CryptographicOperations.ZeroMemory(decrypted.WebcamJpegBytes);
        Assert.All(decrypted.ScreenJpegBytes!, b => Assert.Equal(0, b));
        Assert.All(decrypted.WebcamJpegBytes!, b => Assert.Equal(0, b));

        var tampered = envelope.ToArray();
        tampered[^2] ^= 0x5A;
        Assert.ThrowsAny<CryptographicException>(() =>
            SnapshotEnvelopeCrypto.DecryptManifestToBytes(
                tampered,
                recipientPrivate,
                commandId,
                familyId,
                desktopId,
                mobileId,
                expiresUnix));
    }
}
