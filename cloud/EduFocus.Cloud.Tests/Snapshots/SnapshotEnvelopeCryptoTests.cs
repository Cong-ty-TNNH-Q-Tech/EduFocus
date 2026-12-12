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

        // All-zero X25519 public key rejected by validator
        Assert.False(SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(
            Convert.ToBase64String(new byte[32]),
            out _));
    }
}
