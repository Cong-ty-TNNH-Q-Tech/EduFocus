using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Cloud;

namespace EduFocus.Infrastructure.Cloud;

/// <summary>
/// Verifies offline <c>eflic_v1</c> Ed25519 license lease tokens against a
/// pinned public key compiled into or configured on the desktop host (ADR-25 §3.3).
/// </summary>
public sealed class Ed25519LicenseTokenVerifierAdapter : ILicenseTokenVerifierPort
{
    public const string PublicKeyEnvironmentVariable = "EDUFOCUS_LICENSE_PUBLIC_KEY_BASE64";

    private readonly byte[] _publicKey;

    public Ed25519LicenseTokenVerifierAdapter(string? pinnedPublicKeyBase64 = null)
    {
        var candidate = pinnedPublicKeyBase64;
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = Environment.GetEnvironmentVariable(PublicKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64;

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(candidate.Trim());
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("Pinned Ed25519 license public key is not valid Base64.", nameof(pinnedPublicKeyBase64), ex);
        }

        if (decoded.Length != Curve25519Crypto.KeySizeBytes)
        {
            throw new ArgumentException("Pinned Ed25519 license public key must be 32 bytes.", nameof(pinnedPublicKeyBase64));
        }

        _publicKey = decoded;
    }

    public VerifiedLicenseTokenResult VerifyAndParse(
        string? signedToken,
        Guid expectedFamilyId,
        Guid expectedDesktopDeviceId,
        DateTimeOffset nowUtc,
        long? maxObservedIssuedAtUnixSeconds = null)
    {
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
}
