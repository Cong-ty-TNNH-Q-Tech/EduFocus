using System.Reflection;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Cloud;

namespace EduFocus.Infrastructure.Cloud;

/// <summary>
/// Verifies offline <c>eflic_v1</c> Ed25519 license lease tokens against a
/// pinned public key compiled into the desktop/service host (ADR-25 §3.3).
/// Release builds ignore environment variable overrides and reject the public
/// development key, failing closed when no production key is embedded.
/// </summary>
public sealed class Ed25519LicenseTokenVerifierAdapter : ILicenseTokenVerifierPort
{
    public const string PublicKeyMetadataKey = "LicensePinnedPublicKeyBase64";
    public const string PublicKeyEnvironmentVariable = "EDUFOCUS_LICENSE_PUBLIC_KEY_BASE64";

#if DEBUG
    private const bool DefaultIsReleaseBuild = false;
#else
    private const bool DefaultIsReleaseBuild = true;
#endif

    private readonly byte[]? _publicKey;

    private Ed25519LicenseTokenVerifierAdapter(byte[]? publicKey)
    {
        _publicKey = publicKey;
    }

    public Ed25519LicenseTokenVerifierAdapter(string? pinnedPublicKeyBase64 = null)
    {
        if (!string.IsNullOrWhiteSpace(pinnedPublicKeyBase64))
        {
            _publicKey = DecodeStrictPublicKey(pinnedPublicKeyBase64, nameof(pinnedPublicKeyBase64));
            return;
        }

#if DEBUG
        var candidate = Environment.GetEnvironmentVariable(PublicKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64;
        _publicKey = DecodeStrictPublicKey(candidate, nameof(pinnedPublicKeyBase64));
#else
        _publicKey = null;
#endif
    }

    public bool IsConfigured => _publicKey is { Length: Curve25519Crypto.KeySizeBytes };

    public static Ed25519LicenseTokenVerifierAdapter CreateForHost(
        Assembly hostAssembly,
        bool? isReleaseBuildOverride = null)
    {
        ArgumentNullException.ThrowIfNull(hostAssembly);
        var metadataValue = hostAssembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, PublicKeyMetadataKey, StringComparison.Ordinal))
            ?.Value;

        var isRelease = isReleaseBuildOverride ?? DefaultIsReleaseBuild;
        var envValue = isRelease
            ? null
            : Environment.GetEnvironmentVariable(PublicKeyEnvironmentVariable);

        return CreateFromMetadataValue(metadataValue, isRelease, envValue);
    }

    public static Ed25519LicenseTokenVerifierAdapter CreateFromMetadataValue(
        string? metadataPublicKeyBase64,
        bool isReleaseBuild,
        string? debugEnvironmentPublicKeyBase64 = null)
    {
        if (isReleaseBuild)
        {
            if (!TryDecodeValidPublicKey(metadataPublicKeyBase64, out var pinnedKey))
            {
                return new Ed25519LicenseTokenVerifierAdapter((byte[]?)null);
            }

            var devKey = Convert.FromBase64String(Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64);
            if (pinnedKey.AsSpan().SequenceEqual(devKey))
            {
                return new Ed25519LicenseTokenVerifierAdapter((byte[]?)null);
            }

            return new Ed25519LicenseTokenVerifierAdapter(pinnedKey);
        }

        var candidate = metadataPublicKeyBase64;
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = debugEnvironmentPublicKeyBase64;
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64;

        return TryDecodeValidPublicKey(candidate, out var debugKey)
            ? new Ed25519LicenseTokenVerifierAdapter(debugKey)
            : new Ed25519LicenseTokenVerifierAdapter((byte[]?)null);
    }

    public VerifiedLicenseTokenResult VerifyAndParse(
        string? signedToken,
        Guid expectedFamilyId,
        Guid expectedDesktopDeviceId,
        DateTimeOffset nowUtc,
        long? maxObservedIssuedAtUnixSeconds = null)
    {
        if (_publicKey is not { Length: Curve25519Crypto.KeySizeBytes })
        {
            return new VerifiedLicenseTokenResult(
                IsValid: false,
                IsInGracePeriod: false,
                Payload: null,
                ErrorCode: LicenseTokenErrors.InvalidPublicKey);
        }

        var result = Ed25519LicenseTokenVerifier.VerifyAndParse(
            signedToken,
            _publicKey,
            expectedFamilyId,
            expectedDesktopDeviceId,
            nowUtc,
            maxObservedIssuedAtUnixSeconds);

        var mappedPayload = result.Payload is { } payload
            ? new VerifiedLicensePayload(
                payload.Version,
                payload.FamilyId,
                payload.DesktopDeviceId,
                payload.PlanCode,
                payload.SchoolOrganizationName,
                payload.Entitlements,
                payload.IssuedAtUnixSeconds,
                payload.SubscriptionExpiresUnixSeconds,
                payload.LeaseExpiresUnixSeconds,
                payload.GraceExpiresUnixSeconds)
            : null;

        return new VerifiedLicenseTokenResult(
            result.IsValid,
            result.IsInGracePeriod,
            mappedPayload,
            result.ErrorCode);
    }

    private static byte[] DecodeStrictPublicKey(string base64, string paramName)
    {
        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(base64.Trim());
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("Pinned Ed25519 license public key is not valid Base64.", paramName, ex);
        }

        if (decoded.Length != Curve25519Crypto.KeySizeBytes)
        {
            throw new ArgumentException("Pinned Ed25519 license public key must be 32 bytes.", paramName);
        }

        return decoded;
    }

    private static bool TryDecodeValidPublicKey(string? base64, out byte[] decoded)
    {
        decoded = [];
        if (string.IsNullOrWhiteSpace(base64))
            return false;

        try
        {
            var raw = Convert.FromBase64String(base64.Trim());
            if (raw.Length != Curve25519Crypto.KeySizeBytes)
                return false;

            decoded = raw;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
