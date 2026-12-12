using System.Net;
using System.Text;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Crypto;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Domain.Attention;
using EduFocus.Infrastructure.Attention.Detection;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Ports.DTOs;
using FluentAssertions;
using OpenCvSharp;
using Xunit;

namespace EduFocus.Infrastructure.Tests.Cloud;

public sealed class Ed25519LicenseTokenVerifierAdapterTests
{
    private static readonly byte[] Rfc8032TestVector2Seed =
        Convert.FromHexString("4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb");

    [Fact]
    public void Adapter_verifies_real_rfc8032_ed25519_signed_token_and_rejects_forged_or_mismatched_tokens()
    {
        var adapter = new Ed25519LicenseTokenVerifierAdapter(
            Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64);

        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

        var payload = new LicenseLeasePayloadDto(
            Version: 1,
            FamilyId: familyId,
            DesktopDeviceId: desktopId,
            PlanCode: SubscriptionPlanCodes.B2BSchoolStandard,
            SchoolOrganizationName: "Trường THPT Chuyên Thái Nguyên",
            Entitlements: EntitlementCodes.AllPro,
            IssuedAtUnixSeconds: now.ToUnixTimeSeconds(),
            SubscriptionExpiresUnixSeconds: now.AddDays(300).ToUnixTimeSeconds(),
            LeaseExpiresUnixSeconds: now.AddDays(7).ToUnixTimeSeconds(),
            GraceExpiresUnixSeconds: now.AddDays(10).ToUnixTimeSeconds());

        var signedToken = Ed25519LicenseTokenVerifier.SignToken(
            payload,
            Rfc8032TestVector2Seed);

        var valid = adapter.VerifyAndParse(signedToken, familyId, desktopId, now.AddDays(4));
        valid.IsValid.Should().BeTrue();
        valid.IsInGracePeriod.Should().BeFalse();
        valid.Payload.Should().NotBeNull();
        valid.Payload!.SchoolOrganizationName.Should().Be("Trường THPT Chuyên Thái Nguyên");
        valid.Payload.Entitlements.Should().Contain(DesktopEntitlementCodes.AdvancedAttentionAi);

        // Wrong device ID -> rejected
        var wrongDevice = adapter.VerifyAndParse(signedToken, familyId, Guid.NewGuid(), now.AddDays(1));
        wrongDevice.IsValid.Should().BeFalse();
        wrongDevice.ErrorCode.Should().Be(LicenseTokenErrors.DeviceMismatch);

        // Signed with attacker's random Ed25519 private key -> invalid_signature
        var attackerSeed = new byte[32];
        attackerSeed[0] = 0x42;
        var forgedToken = Ed25519LicenseTokenVerifier.SignToken(payload, attackerSeed);
        var forgedResult = adapter.VerifyAndParse(forgedToken, familyId, desktopId, now);
        forgedResult.IsValid.Should().BeFalse();
        forgedResult.ErrorCode.Should().Be(LicenseTokenErrors.InvalidSignature);
    }

    [Fact]
    public void Release_host_mode_rejects_default_dev_key_and_env_var_overrides_and_accepts_only_embedded_production_key()
    {
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var (prodSeed, prodPub) = Curve25519Crypto.GenerateEd25519KeyPair();
        var prodPubBase64 = Convert.ToBase64String(prodPub);

        var payload = new LicenseLeasePayloadDto(
            Version: 1,
            FamilyId: familyId,
            DesktopDeviceId: desktopId,
            PlanCode: SubscriptionPlanCodes.B2CFamilyYearly,
            SchoolOrganizationName: null,
            Entitlements: EntitlementCodes.AllPro,
            IssuedAtUnixSeconds: now.ToUnixTimeSeconds(),
            SubscriptionExpiresUnixSeconds: now.AddDays(365).ToUnixTimeSeconds(),
            LeaseExpiresUnixSeconds: now.AddDays(7).ToUnixTimeSeconds(),
            GraceExpiresUnixSeconds: now.AddDays(10).ToUnixTimeSeconds());

        var devSignedToken = Ed25519LicenseTokenVerifier.SignToken(payload, Rfc8032TestVector2Seed);
        var prodSignedToken = Ed25519LicenseTokenVerifier.SignToken(payload, prodSeed);

        // 1. Release host with no embedded key fails closed even if env var is supplied
        var unconfiguredRelease = Ed25519LicenseTokenVerifierAdapter.CreateFromMetadataValue(
            metadataPublicKeyBase64: null,
            isReleaseBuild: true,
            debugEnvironmentPublicKeyBase64: prodPubBase64);
        unconfiguredRelease.IsConfigured.Should().BeFalse();
        var unconfRes = unconfiguredRelease.VerifyAndParse(prodSignedToken, familyId, desktopId, now);
        unconfRes.IsValid.Should().BeFalse();
        unconfRes.ErrorCode.Should().Be(LicenseTokenErrors.InvalidPublicKey);

        // 2. Release host MUST reject DefaultDevelopmentPublicKeyBase64 even if injected as metadata
        var devMetadataRelease = Ed25519LicenseTokenVerifierAdapter.CreateFromMetadataValue(
            metadataPublicKeyBase64: Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64,
            isReleaseBuild: true);
        devMetadataRelease.IsConfigured.Should().BeFalse();
        devMetadataRelease.VerifyAndParse(devSignedToken, familyId, desktopId, now).IsValid.Should().BeFalse();

        // 3. Release host with real embedded production public key accepts prod token and rejects dev token
        var prodRelease = Ed25519LicenseTokenVerifierAdapter.CreateFromMetadataValue(
            metadataPublicKeyBase64: prodPubBase64,
            isReleaseBuild: true);
        prodRelease.IsConfigured.Should().BeTrue();
        prodRelease.VerifyAndParse(prodSignedToken, familyId, desktopId, now).IsValid.Should().BeTrue();
        prodRelease.VerifyAndParse(devSignedToken, familyId, desktopId, now).IsValid.Should().BeFalse();

        // 4. Contracts assembly must NOT expose DefaultDevelopmentPrivateSeed field/property
        typeof(Ed25519LicenseTokenVerifier)
            .GetMember("DefaultDevelopmentPrivateSeed")
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task CloudSyncClient_fetches_signed_license_lease_over_http()
    {
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var payload = new LicenseLeasePayloadDto(
            1,
            familyId,
            desktopId,
            SubscriptionPlanCodes.B2CFamilyYearly,
            null,
            EntitlementCodes.AllPro,
            now.ToUnixTimeSeconds(),
            now.AddDays(365).ToUnixTimeSeconds(),
            now.AddDays(7).ToUnixTimeSeconds(),
            now.AddDays(10).ToUnixTimeSeconds());
        var signed = Ed25519LicenseTokenVerifier.SignToken(
            payload,
            Rfc8032TestVector2Seed);
        var responseDto = new LicenseLeaseResponseDto(
            signed,
            payload,
            Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64,
            now);

        using var httpClient = new HttpClient(new StubHttpHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(responseDto, ApiJson.Options),
                    Encoding.UTF8,
                    "application/json")
            }));

        var syncClient = new CloudSyncClient(httpClient, "2.1.0", allowInsecureDevelopmentEndpoints: true);
        var fetched = await syncClient.FetchLicenseLeaseAsync(
            new Uri("http://localhost:5080"),
            "efd_test_desktop_token");

        fetched.Should().NotBeNull();
        fetched!.SignedToken.Should().Be(signed);
        fetched.Payload.PlanCode.Should().Be(SubscriptionPlanCodes.B2CFamilyYearly);
    }

    [Fact]
    public void TwoStageDetector_dynamically_unlocks_and_degrades_gaze_yawn_when_license_entitlement_changes()
    {
        var entitled = false;
        var stage1 = new StubStage1();
        var stage2 = new StubStage2();

        using var detector = new TwoStageFaceAndGazeDetector(
            stage1,
            stage2,
            logger: null,
            isSecondStageAllowed: () => entitled);
        using var frame = new Mat(480, 640, MatType.CV_8UC3, Scalar.All(100));

        // Initially unentitled -> basic head-pose only
        detector.Capabilities.Should().Be(AttentionCapabilities.BasicHeadPoseOnly);
        detector.Detect(frame).EyeAspectRatio.Should().BeNull();

        // License activated at runtime without restarting app -> Stage-2 FaceMesh+Iris immediately unlocks!
        entitled = true;
        detector.Capabilities.Should().Be(AttentionCapabilities.EyeGazeAndYawn);
        detector.Detect(frame).EyeAspectRatio.Should().BeApproximately(0.28, 1e-4);

        // License expires -> degrades back to Stage-1 cleanly
        entitled = false;
        detector.Capabilities.Should().Be(AttentionCapabilities.BasicHeadPoseOnly);
        detector.Detect(frame).EyeAspectRatio.Should().BeNull();
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class StubStage1 : IFaceDetector
    {
        public string Name => "yunet";
        public string Model => "yunet";
        public long LoadMs => 1;
        public FaceObservation Detect(Mat bgrFrame) => new(
            true, true, 1, 0.9f, 100, 100, 160, 160,
            new Landmark(140, 150), new Landmark(220, 150), new Landmark(180, 180),
            new Landmark(150, 220), new Landmark(210, 220),
            2, 0.02, 0.02, true);
        public void Dispose() { }
    }

    private sealed class StubStage2 : IFaceLandmarkIrisExtractor
    {
        public string ModelInfo => "facemesh-478";
        public long LoadMs => 2;
        public FaceMeshIrisExtractionResult? Extract(Mat bgrFrame, Rect faceRoi) =>
            new(true, 0.95f, 0.28, 0.20, 0.05, -0.02, true, 0.02, 0.02);
        public void Dispose() { }
    }
}
