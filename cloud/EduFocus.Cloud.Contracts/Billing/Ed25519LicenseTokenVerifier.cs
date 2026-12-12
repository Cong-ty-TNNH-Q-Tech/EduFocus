using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Crypto;
using EduFocus.Cloud.Contracts.Json;

namespace EduFocus.Cloud.Contracts.Billing;

public static class LicenseTokenErrors
{
    public const string MalformedToken = "malformed_token";
    public const string InvalidPublicKey = "invalid_public_key";
    public const string InvalidSignature = "invalid_signature";
    public const string UnsupportedVersion = "unsupported_version";
    public const string FamilyMismatch = "family_mismatch";
    public const string DeviceMismatch = "device_mismatch";
    public const string ClockRollback = "clock_rollback";
    public const string LeaseExpired = "lease_expired";
}

public sealed record LicenseVerificationResult(
    bool IsValid,
    bool IsInGracePeriod,
    LicenseLeasePayloadDto? Payload,
    string? ErrorCode = null)
{
    public static LicenseVerificationResult Invalid(string errorCode) =>
        new(false, false, null, errorCode);

    public bool HasEntitlement(string entitlementCode) =>
        IsValid
        && Payload?.Entitlements is { } list
        && list.Contains(entitlementCode, StringComparer.Ordinal);
}

/// <summary>
/// Shared Ed25519 verifier for offline license lease tokens (<c>eflic_v1.&lt;payload&gt;.&lt;sig&gt;</c>).
/// Used identically by Desktop SQLCipher validation and Cloud/E2E tests.
/// </summary>
public static class Ed25519LicenseTokenVerifier
{
    public const string TokenPrefix = "eflic_v1";
    public const int CurrentVersion = 1;
    public const int MaxTokenLength = 4096;

    /// <summary>
    /// Non-production development/test Ed25519 public key paired with the development seed.
    /// Production deployments override via configuration and embedded release build key.
    /// </summary>
    public const string DefaultDevelopmentPublicKeyBase64 =
        "PUAXw+hDiVqStwqnTRt+vJyYLM8uxJaMwM1V8Sr0Zgw=";

    public static readonly byte[] DefaultDevelopmentPrivateSeed =
        Convert.FromHexString("4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb");

    public static string GetDefaultDevelopmentPublicKeyBase64() =>
        Convert.ToBase64String(Curve25519Crypto.GetEd25519PublicKey(DefaultDevelopmentPrivateSeed));

    public static string SignToken(
        LicenseLeasePayloadDto payload,
        ReadOnlySpan<byte> privateKeySeed)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (privateKeySeed.Length != Curve25519Crypto.KeySizeBytes)
        {
            throw new ArgumentException("Ed25519 private key seed must be 32 bytes.", nameof(privateKeySeed));
        }

        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, ApiJson.Options);
        var payloadSegment = Base64Url.EncodeToString(jsonBytes);
        var signingInput = $"{TokenPrefix}.{payloadSegment}";
        var signature = Curve25519Crypto.SignEd25519(privateKeySeed, Encoding.ASCII.GetBytes(signingInput));
        var signatureSegment = Base64Url.EncodeToString(signature);
        return $"{signingInput}.{signatureSegment}";
    }

    public static LicenseVerificationResult VerifyAndParse(
        string? signedToken,
        ReadOnlySpan<byte> publicKey,
        Guid expectedFamilyId,
        Guid expectedDesktopDeviceId,
        DateTimeOffset nowUtc,
        long? maxObservedIssuedAtUnixSeconds = null)
    {
        if (publicKey.Length != Curve25519Crypto.KeySizeBytes)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.InvalidPublicKey);
        }

        if (string.IsNullOrWhiteSpace(signedToken) || signedToken.Length > MaxTokenLength)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.MalformedToken);
        }

        var trimmed = signedToken.Trim();
        var parts = trimmed.Split('.');
        if (parts.Length != 3 || !string.Equals(parts[0], TokenPrefix, StringComparison.Ordinal))
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.MalformedToken);
        }

        byte[] payloadBytes;
        byte[] signatureBytes;
        try
        {
            payloadBytes = Base64Url.DecodeFromChars(parts[1]);
            signatureBytes = Base64Url.DecodeFromChars(parts[2]);
        }
        catch (FormatException)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.MalformedToken);
        }

        if (signatureBytes.Length != Curve25519Crypto.SignatureSizeBytes)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.InvalidSignature);
        }

        var signingInputBytes = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        if (!Curve25519Crypto.VerifyEd25519(publicKey, signingInputBytes, signatureBytes))
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.InvalidSignature);
        }

        LicenseLeasePayloadDto? payload;
        try
        {
            payload = JsonSerializer.Deserialize<LicenseLeasePayloadDto>(payloadBytes, ApiJson.Options);
        }
        catch (JsonException)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.MalformedToken);
        }

        if (payload is null)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.MalformedToken);
        }

        if (payload.Version != CurrentVersion)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.UnsupportedVersion);
        }

        if (expectedFamilyId != Guid.Empty && payload.FamilyId != expectedFamilyId)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.FamilyMismatch);
        }

        if (expectedDesktopDeviceId != Guid.Empty && payload.DesktopDeviceId != expectedDesktopDeviceId)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.DeviceMismatch);
        }

        var nowUnix = nowUtc.ToUnixTimeSeconds();

        // Reject wall-clock rollback significantly behind the token's own iat or highest observed timestamp.
        var floorUnix = Math.Max(
            payload.IssuedAtUnixSeconds - 300,
            (maxObservedIssuedAtUnixSeconds ?? 0) - 300);
        if (nowUnix < floorUnix)
        {
            return LicenseVerificationResult.Invalid(LicenseTokenErrors.ClockRollback);
        }

        var effectiveGraceEnd = Math.Max(payload.LeaseExpiresUnixSeconds, payload.GraceExpiresUnixSeconds);
        if (nowUnix > effectiveGraceEnd || payload.SubscriptionExpiresUnixSeconds <= 0)
        {
            return new LicenseVerificationResult(false, false, payload, LicenseTokenErrors.LeaseExpired);
        }

        var inGrace = nowUnix > payload.LeaseExpiresUnixSeconds || nowUnix > payload.SubscriptionExpiresUnixSeconds;
        return new LicenseVerificationResult(true, inGrace, payload);
    }
}
