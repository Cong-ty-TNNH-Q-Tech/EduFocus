using System.Numerics;
using System.Security.Cryptography;
using EduFocus.Domain.Common;

namespace EduFocus.Domain.Entities;

/// <summary>
/// Locally pinned X25519 public key for a paired parent mobile device stored in
/// SQLCipher (<c>ADR-24 §3.1</c>). Prevents a compromised Cloud Relay from
/// substituting an attacker's X25519 public key (MITM) without explicit local
/// Parent PIN approval.
/// </summary>
public sealed class CloudTrustedDevice
{
    public const int MaxDisplayNameLength = 128;
    public const int MaxPlatformLength = 32;
    public const int MaxPublicKeyBase64Length = 64;
    public const int MaxFingerprintLength = 64;

    private CloudTrustedDevice(
        Guid id,
        Guid deviceId,
        string displayName,
        string platform,
        string snapshotPublicKeyBase64,
        string keyFingerprintSha256,
        DateTime pinnedAtUtc,
        DateTime? approvedByParentAtUtc,
        DateTime? revokedAtUtc,
        DateTime updatedAtUtc)
    {
        Id = id;
        DeviceId = deviceId;
        DisplayName = displayName;
        Platform = platform;
        SnapshotPublicKeyBase64 = snapshotPublicKeyBase64;
        KeyFingerprintSha256 = keyFingerprintSha256;
        PinnedAtUtc = pinnedAtUtc;
        ApprovedByParentAtUtc = approvedByParentAtUtc;
        RevokedAtUtc = revokedAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid Id { get; }

    public Guid DeviceId { get; private set; }

    public string DisplayName { get; private set; }

    public string Platform { get; private set; }

    public string SnapshotPublicKeyBase64 { get; private set; }

    public string KeyFingerprintSha256 { get; private set; }

    public DateTime PinnedAtUtc { get; private set; }

    public DateTime? ApprovedByParentAtUtc { get; private set; }

    public DateTime? RevokedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public bool IsActive => RevokedAtUtc is null;

    public static CloudTrustedDevice PinNew(
        Guid deviceId,
        string displayName,
        string platform,
        string snapshotPublicKeyBase64,
        string keyFingerprintSha256,
        DateTime nowUtc,
        bool approvedByParent = false,
        Guid? id = null)
    {
        if (deviceId == Guid.Empty)
            throw new ArgumentException("DeviceId is required.", nameof(deviceId));

        Guard.NotNullOrWhiteSpace(displayName, nameof(displayName));
        var cleanName = displayName.Trim();
        Guard.MaxLength(cleanName, MaxDisplayNameLength, nameof(displayName));

        var cleanPlatform = string.IsNullOrWhiteSpace(platform) ? "android" : platform.Trim();
        Guard.MaxLength(cleanPlatform, MaxPlatformLength, nameof(platform));

        Guard.NotNullOrWhiteSpace(snapshotPublicKeyBase64, nameof(snapshotPublicKeyBase64));
        var cleanPub = snapshotPublicKeyBase64.Trim();
        Guard.MaxLength(cleanPub, MaxPublicKeyBase64Length, nameof(snapshotPublicKeyBase64));

        Guard.NotNullOrWhiteSpace(keyFingerprintSha256, nameof(keyFingerprintSha256));
        var cleanFp = keyFingerprintSha256.Trim().ToUpperInvariant();
        Guard.MaxLength(cleanFp, MaxFingerprintLength, nameof(keyFingerprintSha256));

        Guard.Utc(nowUtc, nameof(nowUtc));

        return new CloudTrustedDevice(
            id is { } candidate && candidate != Guid.Empty ? candidate : Guid.NewGuid(),
            deviceId,
            cleanName,
            cleanPlatform,
            cleanPub,
            cleanFp,
            nowUtc,
            approvedByParent ? nowUtc : null,
            revokedAtUtc: null,
            updatedAtUtc: nowUtc);
    }

    public CloudTrustedDevice ApproveRotatedKey(
        string newPublicKeyBase64,
        string newKeyFingerprintSha256,
        string? displayName,
        DateTime nowUtc)
    {
        Guard.NotNullOrWhiteSpace(newPublicKeyBase64, nameof(newPublicKeyBase64));
        var cleanPub = newPublicKeyBase64.Trim();
        Guard.MaxLength(cleanPub, MaxPublicKeyBase64Length, nameof(newPublicKeyBase64));

        Guard.NotNullOrWhiteSpace(newKeyFingerprintSha256, nameof(newKeyFingerprintSha256));
        var cleanFp = newKeyFingerprintSha256.Trim().ToUpperInvariant();
        Guard.MaxLength(cleanFp, MaxFingerprintLength, nameof(newKeyFingerprintSha256));

        Guard.Utc(nowUtc, nameof(nowUtc));

        var resolvedName = string.IsNullOrWhiteSpace(displayName)
            ? DisplayName
            : displayName.Trim();
        Guard.MaxLength(resolvedName, MaxDisplayNameLength, nameof(displayName));

        return new CloudTrustedDevice(
            Id,
            DeviceId,
            resolvedName,
            Platform,
            cleanPub,
            cleanFp,
            nowUtc,
            approvedByParentAtUtc: nowUtc,
            revokedAtUtc: null,
            updatedAtUtc: nowUtc);
    }

    public static bool IsValidX25519PublicKey(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != 32)
            return false;

        var p = (BigInteger.One << 255) - 19;
        var a24 = new BigInteger(121665);

        Span<byte> uMasked = stackalloc byte[32];
        publicKey.CopyTo(uMasked);
        uMasked[31] &= 0x7F;

        var k = (BigInteger.One << 254) + new BigInteger(8);
        var x1 = ModField(new BigInteger(uMasked, isUnsigned: true, isBigEndian: false), p);
        var x2 = BigInteger.One;
        var z2 = BigInteger.Zero;
        var x3 = x1;
        var z3 = BigInteger.One;
        var swap = 0;

        for (var t = 254; t >= 0; t--)
        {
            var kt = (int)((k >> t) & BigInteger.One);
            swap ^= kt;
            if (swap != 0)
            {
                (x2, x3) = (x3, x2);
                (z2, z3) = (z3, z2);
            }

            swap = kt;
            var a = ModField(x2 + z2, p);
            var aa = ModField(a * a, p);
            var b = ModField(x2 - z2, p);
            var bb = ModField(b * b, p);
            var e = ModField(aa - bb, p);
            var c = ModField(x3 + z3, p);
            var d = ModField(x3 - z3, p);
            var da = ModField(d * a, p);
            var cb = ModField(c * b, p);
            var sum = ModField(da + cb, p);
            var diff = ModField(da - cb, p);
            x3 = ModField(sum * sum, p);
            z3 = ModField(x1 * ModField(diff * diff, p), p);
            x2 = ModField(aa * bb, p);
            z2 = ModField(e * ModField(aa + ModField(a24 * e, p), p), p);
        }

        if (swap != 0)
        {
            (x2, x3) = (x3, x2);
            (z2, z3) = (z3, z2);
        }

        var shared = ModField(x2 * BigInteger.ModPow(z2, p - 2, p), p);
        return !shared.IsZero;
    }

    private static BigInteger ModField(BigInteger value, BigInteger p)
    {
        var rem = value % p;
        return rem.Sign < 0 ? rem + p : rem;
    }
}
