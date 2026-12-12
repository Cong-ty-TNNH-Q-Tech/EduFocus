using System.Buffers.Text;
using System.Text;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Tests.Billing;

public sealed class LicenseLeaseSignatureTests
{
    [Fact]
    public void Curve25519Crypto_matches_official_ietf_rfc8032_ed25519_test_vectors()
    {
        // RFC 8032 §7.1 TEST 1 (empty message)
        var sk1 = Convert.FromHexString("9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60");
        var expectedPk1 = Convert.FromHexString("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a");
        var expectedSig1 = Convert.FromHexString(
            "e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e06522490155" +
            "5fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b");

        var pk1 = Curve25519Crypto.GetEd25519PublicKey(sk1);
        var sig1 = Curve25519Crypto.SignEd25519(sk1, []);
        Assert.Equal(expectedPk1, pk1);
        Assert.Equal(expectedSig1, sig1);
        Assert.True(Curve25519Crypto.VerifyEd25519(pk1, [], sig1));

        // RFC 8032 §7.1 TEST 2 (1-byte message 0x72)
        var sk2 = Convert.FromHexString("4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb");
        var expectedPk2 = Convert.FromHexString("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c");
        var msg2 = new byte[] { 0x72 };
        var expectedSig2 = Convert.FromHexString(
            "92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da" +
            "085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00");

        var pk2 = Curve25519Crypto.GetEd25519PublicKey(sk2);
        var sig2 = Curve25519Crypto.SignEd25519(sk2, msg2);
        Assert.Equal(expectedPk2, pk2);
        Assert.Equal(expectedSig2, sig2);
        Assert.True(Curve25519Crypto.VerifyEd25519(pk2, msg2, sig2));
        Assert.Equal(
            Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64,
            Convert.ToBase64String(pk2));
    }

    [Fact]
    public void Curve25519Crypto_matches_official_ietf_rfc7748_x25519_test_vector()
    {
        // RFC 7748 §6.1 Alice-Bob ECDH test vector
        var alicePriv = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
        var expectedAlicePub = Convert.FromHexString("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a");
        var bobPriv = Convert.FromHexString("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
        var expectedBobPub = Convert.FromHexString("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f");
        var expectedShared = Convert.FromHexString("4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742");

        var alicePub = Curve25519Crypto.GetX25519PublicKey(alicePriv);
        var bobPub = Curve25519Crypto.GetX25519PublicKey(bobPriv);
        Assert.Equal(expectedAlicePub, alicePub);
        Assert.Equal(expectedBobPub, bobPub);

        var shared1 = Curve25519Crypto.ComputeX25519SharedSecret(alicePriv, bobPub);
        var shared2 = Curve25519Crypto.ComputeX25519SharedSecret(bobPriv, alicePub);
        Assert.Equal(expectedShared, shared1);
        Assert.Equal(expectedShared, shared2);
    }

    [Fact]
    public void Signed_eflic_v1_lease_verifies_and_rejects_any_payload_or_device_tampering()
    {
        var (seed, pubKey) = Curve25519Crypto.GenerateEd25519KeyPair();
        var signer = new Ed25519LicenseLeaseSigner(Options.Create(new BillingOptions
        {
            LicenseSigningPrivateKeyBase64 = Convert.ToBase64String(seed),
            LeaseDurationDays = 7,
        }));

        var now = new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var subEnd = now.AddDays(30);
        var graceEnd = subEnd.AddHours(72);

        var status = new FamilySubscriptionStatusDto(
            familyId,
            SubscriptionPlanCodes.B2BSchoolStandard,
            "Gói Tập thể Nhà trường",
            SubscriptionStatusCode.Active,
            SubscriptionSourceCode.SchoolVoucher,
            now.AddDays(-5),
            subEnd,
            graceEnd,
            "Trường THPT Chuyên Thái Nguyên",
            "11B5",
            EntitlementCodes.AllPro,
            2,
            2,
            now);

        var lease = signer.IssueLease(status, desktopId, now);
        Assert.StartsWith("eflic_v1.", lease.SignedToken);

        // 1. Valid verification during normal 7-day lease window
        var ok = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            now.AddDays(5));
        Assert.True(ok.IsValid);
        Assert.False(ok.IsInGracePeriod);
        Assert.True(ok.HasEntitlement(EntitlementCodes.AdvancedAttentionAi));
        Assert.True(ok.HasEntitlement(EntitlementCodes.LiveSnapshot));
        Assert.Equal("Trường THPT Chuyên Thái Nguyên", ok.Payload!.SchoolOrganizationName);

        // 2. Wrong DesktopDeviceId rejected (cannot copy lease token to another student PC)
        var wrongDevice = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            Guid.NewGuid(),
            now);
        Assert.False(wrongDevice.IsValid);
        Assert.Equal(LicenseTokenErrors.DeviceMismatch, wrongDevice.ErrorCode);

        // 3. Tamper 1 character in payload JSON (e.g. changing plan or entitlements)
        var parts = lease.SignedToken.Split('.');
        var payloadJson = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[1]))
            .Replace("b2b_school_standard", "b2c_family_yearly");
        var tamperedToken = $"{parts[0]}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payloadJson))}.{parts[2]}";
        var tampered = Ed25519LicenseTokenVerifier.VerifyAndParse(
            tamperedToken,
            pubKey,
            familyId,
            desktopId,
            now);
        Assert.False(tampered.IsValid);
        Assert.Equal(LicenseTokenErrors.InvalidSignature, tampered.ErrorCode);

        // 4. Tamper 1 bit in Ed25519 signature
        var sigBytes = Base64Url.DecodeFromChars(parts[2]);
        sigBytes[10] ^= 0x01;
        var badSigToken = $"{parts[0]}.{parts[1]}.{Base64Url.EncodeToString(sigBytes)}";
        var badSig = Ed25519LicenseTokenVerifier.VerifyAndParse(
            badSigToken,
            pubKey,
            familyId,
            desktopId,
            now);
        Assert.False(badSig.IsValid);
        Assert.Equal(LicenseTokenErrors.InvalidSignature, badSig.ErrorCode);

        // 5. Clock rollback past iat rejected
        var rolledBack = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            now.AddHours(-2));
        Assert.False(rolledBack.IsValid);
        Assert.Equal(LicenseTokenErrors.ClockRollback, rolledBack.ErrorCode);

        // 6. Expired past 7-day lease + 72h offline grace (Day 10 + 1 min) rejected EVEN THOUGH subscription has 20 days left!
        var inOfflineGrace = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            now.AddDays(8));
        Assert.True(inOfflineGrace.IsValid);
        Assert.True(inOfflineGrace.IsInGracePeriod);

        var expiredOfflineLease = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            now.AddDays(10).AddMinutes(1));
        Assert.False(expiredOfflineLease.IsValid);
        Assert.Equal(LicenseTokenErrors.LeaseExpired, expiredOfflineLease.ErrorCode);

        // 7. Same-second verification of an already-expired subscription MUST return LeaseExpired (never IsValid = true)
        var expiredStatus = status with
        {
            Status = SubscriptionStatusCode.Expired,
            CurrentPeriodEndUtc = now.AddDays(-2),
            GraceUntilUtc = now.AddDays(-1),
            Entitlements = [],
        };
        var expiredLease = signer.IssueLease(expiredStatus, desktopId, now);
        var sameSecondCheck = Ed25519LicenseTokenVerifier.VerifyAndParse(
            expiredLease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            now);
        Assert.False(sameSecondCheck.IsValid);
        Assert.Equal(LicenseTokenErrors.LeaseExpired, sameSecondCheck.ErrorCode);
    }

    [Fact]
    public void Production_signer_fails_closed_without_generating_ephemeral_random_keys_when_unconfigured()
    {
        var prodEnv = new StubHostEnvironment("Production");
        var signer = new Ed25519LicenseLeaseSigner(
            Options.Create(new BillingOptions { LicenseSigningPrivateKeyBase64 = "" }),
            prodEnv);

        Assert.False(signer.IsConfigured);
        Assert.Empty(signer.PublicKeyBase64);

        var now = DateTimeOffset.UtcNow;
        var status = new FamilySubscriptionStatusDto(
            Guid.NewGuid(),
            SubscriptionPlanCodes.B2CFamilyYearly,
            "Gói Năm",
            SubscriptionStatusCode.Active,
            SubscriptionSourceCode.VietQrPayOs,
            now,
            now.AddYears(1),
            now.AddYears(1).AddHours(72),
            null,
            null,
            EntitlementCodes.AllPro,
            3,
            3,
            now);

        Assert.Throws<InvalidOperationException>(() => signer.IssueLease(status, Guid.NewGuid(), now));
    }

    private sealed class StubHostEnvironment(string environmentName) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "EduFocus.Cloud.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
