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
    bool IsConfigured { get; }

    string PublicKeyBase64 { get; }

    LicenseLeaseResponseDto IssueLease(
        FamilySubscriptionStatusDto status,
        Guid desktopDeviceId,
        DateTimeOffset nowUtc);
}

public sealed class Ed25519LicenseLeaseSigner : ILicenseLeaseSigner
{
    private readonly byte[]? _privateSeed;
    private readonly int _leaseDurationDays;
    private readonly int _gracePeriodHours;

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
                _privateSeed = null;
                PublicKeyBase64 = string.Empty;
                logger?.LogWarning(
                    "Billing:LicenseSigningPrivateKeyBase64 is not configured in Production; /v1/license/lease will fail closed (503) until a persistent Ed25519 private key is configured.");
            }
            else
            {
                _privateSeed = [.. BillingOptions.DefaultDevelopmentLicensePrivateSeed];
                PublicKeyBase64 = Convert.ToBase64String(Curve25519Crypto.GetEd25519PublicKey(_privateSeed));
            }
        }
        else if (!BillingOptions.TryDecodePrivateSeed(cfg.LicenseSigningPrivateKeyBase64, out var seed))
        {
            throw new InvalidOperationException("Billing:LicenseSigningPrivateKeyBase64 must decode to 32 bytes.");
        }
        else if (environment?.IsProduction() == true && BillingOptions.UsesDefaultDevelopmentKey(cfg.LicenseSigningPrivateKeyBase64))
        {
            throw new InvalidOperationException("Billing:LicenseSigningPrivateKeyBase64 cannot use the public development seed in Production.");
        }
        else
        {
            _privateSeed = seed;
            PublicKeyBase64 = Convert.ToBase64String(Curve25519Crypto.GetEd25519PublicKey(_privateSeed));
        }

        _leaseDurationDays = Math.Clamp(cfg.LeaseDurationDays, 1, 30);
        _gracePeriodHours = Math.Clamp(cfg.GracePeriodHours, 0, 336);
    }

    public bool IsConfigured => _privateSeed is { Length: Curve25519Crypto.KeySizeBytes };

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

        if (_privateSeed is null)
        {
            throw new InvalidOperationException(
                "Offline license signing key is not configured for Production (Billing:LicenseSigningPrivateKeyBase64).");
        }

        var nowUnix = nowUtc.ToUnixTimeSeconds();
        long subExpUnix;
        long graceExpUnix;
        long leaseExpUnix;

        if (status.Status == SubscriptionStatusCode.Expired || status.Entitlements.Count == 0)
        {
            subExpUnix = status.CurrentPeriodEndUtc?.ToUnixTimeSeconds() ?? 0;
            leaseExpUnix = nowUnix - 1;
            graceExpUnix = Math.Min(status.GraceUntilUtc?.ToUnixTimeSeconds() ?? 0, nowUnix - 1);
        }
        else
        {
            var maxLeaseEndUtc = nowUtc.AddDays(_leaseDurationDays);
            var subEndUtc = status.CurrentPeriodEndUtc ?? maxLeaseEndUtc;
            var subGraceCapUtc = status.GraceUntilUtc ?? subEndUtc.AddHours(_gracePeriodHours);

            subExpUnix = subEndUtc.ToUnixTimeSeconds();
            var subGraceCapUnix = subGraceCapUtc.ToUnixTimeSeconds();
            var maxLeaseEndUnix = maxLeaseEndUtc.ToUnixTimeSeconds();
            var maxOfflineGraceEndUnix = maxLeaseEndUtc.AddHours(_gracePeriodHours).ToUnixTimeSeconds();

            leaseExpUnix = Math.Min(maxLeaseEndUnix, Math.Max(nowUnix, Math.Min(subExpUnix, subGraceCapUnix)));
            graceExpUnix = Math.Min(maxOfflineGraceEndUnix, subGraceCapUnix);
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
