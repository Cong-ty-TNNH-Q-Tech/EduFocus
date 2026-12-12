using System.Security.Cryptography;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public interface ILicenseLeaseSigner
{
    string PublicKeyBase64 { get; }

    LicenseLeaseResponseDto IssueLease(
        FamilySubscriptionStatusDto status,
        Guid desktopDeviceId,
        DateTimeOffset nowUtc);
}

public sealed class Ed25519LicenseLeaseSigner : ILicenseLeaseSigner
{
    private readonly byte[] _privateSeed;
    private readonly int _leaseDurationDays;

    public Ed25519LicenseLeaseSigner(
        IOptions<BillingOptions> options,
        IHostEnvironment? environment = null,
        ILogger<Ed25519LicenseLeaseSigner>? logger = null)
    {
        var cfg = options.Value;
        if (string.IsNullOrWhiteSpace(cfg.LicenseSigningPrivateKeyBase64))
        {
            if (environment?.IsProduction() == true)
            {
                _privateSeed = RandomNumberGenerator.GetBytes(Curve25519Crypto.KeySizeBytes);
                logger?.LogWarning(
                    "Billing:LicenseSigningPrivateKeyBase64 is not set in Production; generated an ephemeral Ed25519 signing key. Configure Billing__LicenseSigningPrivateKeyBase64 to persist offline lease verification across restarts.");
            }
            else
            {
                _privateSeed = [.. Ed25519LicenseTokenVerifier.DefaultDevelopmentPrivateSeed];
            }
        }
        else if (!BillingOptions.TryDecodePrivateSeed(cfg.LicenseSigningPrivateKeyBase64, out _privateSeed))
        {
            throw new InvalidOperationException("Billing:LicenseSigningPrivateKeyBase64 must decode to 32 bytes.");
        }

        _leaseDurationDays = Math.Clamp(cfg.LeaseDurationDays, 1, 30);
        PublicKeyBase64 = Convert.ToBase64String(Curve25519Crypto.GetEd25519PublicKey(_privateSeed));
    }

    public string PublicKeyBase64 { get; }

    public LicenseLeaseResponseDto IssueLease(
        FamilySubscriptionStatusDto status,
        Guid desktopDeviceId,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (desktopDeviceId == Guid.Empty)
        {
            throw new ArgumentException("Desktop device id is required.", nameof(desktopDeviceId));
        }

        var nowUnix = nowUtc.ToUnixTimeSeconds();
        long subExpUnix;
        long graceExpUnix;
        long leaseExpUnix;

        if (status.Status == SubscriptionStatusCode.Expired || status.Entitlements.Count == 0)
        {
            subExpUnix = status.CurrentPeriodEndUtc?.ToUnixTimeSeconds() ?? 0;
            graceExpUnix = status.GraceUntilUtc?.ToUnixTimeSeconds() ?? 0;
            leaseExpUnix = nowUnix;
        }
        else
        {
            subExpUnix = (status.CurrentPeriodEndUtc ?? nowUtc.AddDays(_leaseDurationDays)).ToUnixTimeSeconds();
            graceExpUnix = (status.GraceUntilUtc ?? nowUtc.AddDays(_leaseDurationDays)).ToUnixTimeSeconds();
            var maxOfflineUnix = nowUtc.AddDays(_leaseDurationDays).ToUnixTimeSeconds();
            leaseExpUnix = Math.Min(maxOfflineUnix, graceExpUnix);
        }

        var payload = new LicenseLeasePayloadDto(
            Version: Ed25519LicenseTokenVerifier.CurrentVersion,
            FamilyId: status.FamilyId,
            DesktopDeviceId: desktopDeviceId,
            PlanCode: status.PlanCode,
            SchoolOrganizationName: status.SchoolOrganizationName,
            Entitlements: status.Entitlements,
            IssuedAtUnixSeconds: nowUnix,
            SubscriptionExpiresUnixSeconds: subExpUnix,
            LeaseExpiresUnixSeconds: leaseExpUnix,
            GraceExpiresUnixSeconds: graceExpUnix);

        var signedToken = Ed25519LicenseTokenVerifier.SignToken(payload, _privateSeed);
        return new LicenseLeaseResponseDto(signedToken, payload, PublicKeyBase64, nowUtc);
    }
}
