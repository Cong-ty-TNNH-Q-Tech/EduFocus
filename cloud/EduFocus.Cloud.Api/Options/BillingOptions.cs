using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;

namespace EduFocus.Cloud.Api.Options;

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    public int TrialDays { get; set; } = 14;

    public int GracePeriodHours { get; set; } = 72;

    public int LeaseDurationDays { get; set; } = 7;

    /// <summary>
    /// Base64-encoded 32-byte Ed25519 private key seed used to sign offline license leases.
    /// When empty, Development/Testing uses the deterministic development seed while Production
    /// generates a random per-instance Ed25519 seed (never using the public dev seed in Production).
    /// </summary>
    public string LicenseSigningPrivateKeyBase64 { get; set; } = string.Empty;

    public const string DefaultDevelopmentPayOsWebhookSecret = "dev-payos-webhook-hmac-secret-key-2026";

    public const string DefaultDevelopmentGooglePlayVerificationSecret = "dev-google-play-verify-hmac-secret-2026";

    public string Provider { get; set; } = "VietQrPayOs";

    public bool AllowSandboxInProduction { get; set; }

    public string PayOsWebhookSecret { get; set; } = string.Empty;

    public string GooglePlayVerificationSecret { get; set; } = string.Empty;

    public string VietQrBankBin { get; set; } = "970422";

    public string VietQrAccountNumber { get; set; } = "0888999777";

    public string VietQrAccountName { get; set; } = "CONG TY TNHH Q TECH";

    public string CheckoutBaseUrl { get; set; } = "https://pay.payos.vn/web";

    /// <summary>
    /// Optional platform-level key for creating new SchoolOrganization contracts via POST /v1/school-admin/organizations.
    /// </summary>
    public string PlatformAdminApiKey { get; set; } = string.Empty;

    public static bool TryDecodePrivateSeed(string? base64, out byte[] seed)
    {
        seed = [];
        if (string.IsNullOrWhiteSpace(base64))
        {
            return false;
        }

        try
        {
            var decoded = Convert.FromBase64String(base64.Trim());
            if (decoded.Length != Curve25519Crypto.KeySizeBytes)
            {
                return false;
            }

            seed = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static bool UsesDefaultDevelopmentKey(string? base64) =>
        TryDecodePrivateSeed(base64, out var decoded)
        && decoded.AsSpan().SequenceEqual(Ed25519LicenseTokenVerifier.DefaultDevelopmentPrivateSeed);

    public static bool UsesDefaultDevelopmentPayOsSecret(string? secret) =>
        !string.IsNullOrWhiteSpace(secret)
        && string.Equals(secret.Trim(), DefaultDevelopmentPayOsWebhookSecret, StringComparison.Ordinal);

    public static bool UsesDefaultDevelopmentGooglePlaySecret(string? secret) =>
        !string.IsNullOrWhiteSpace(secret)
        && string.Equals(secret.Trim(), DefaultDevelopmentGooglePlayVerificationSecret, StringComparison.Ordinal);
}
