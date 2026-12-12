using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ContractCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;
using ContractCommandOutcome = EduFocus.Cloud.Contracts.Commands.RemoteCommandOutcome;
using ContractCommandStatus = EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus;
using ContractSyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class Phase9EndToEndFlowTests
{
    private const string PlatformAdminKey = "phase9-e2e-platform-admin-secret-2026";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Complete_Phase9_journey_verifies_school_voucher_Ed25519_lease_gaze_yawn_sync_E2EE_burn_on_read_INV_B2B_01_and_INV_PRIV_01()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:TrialDays"] = "0",
                ["Billing:GracePeriodHours"] = "0",
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
            });

        using var anon = factory.CreateClient();

        // 1. Pair Desktop + Parent Mobile (starts unlicensed because TrialDays = 0)
        var pairResp = await anon.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Góc học tập An", "windows", "2.7.0", "Asia/Ho_Chi_Minh"),
            Json);
        Assert.Equal(HttpStatusCode.OK, pairResp.StatusCode);
        var pair = (await pairResp.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        var claimResp = await anon.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(pair.Code, "Pixel Phụ huynh", "android", "2.7.0"),
            Json);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);
        var claimed = (await claimResp.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json))!;

        using var desktop = CreateBearerClient(factory, pair.DesktopToken);
        using var mobile = CreateBearerClient(factory, claimed.MobileToken);

        var linkStatus = (await desktop.GetFromJsonAsync<LinkStatusResponse>("/v1/link/status", Json))!;
        var familyId = linkStatus.FamilyId!.Value;
        var desktopDeviceId = linkStatus.DeviceId!.Value;
        var mobileDeviceId = claimed.DeviceId;

        // Unlicensed family must receive 402 PaymentRequired on capture_snapshot before activating plan
        var preLicenseSnap = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                ContractCommandKind.CaptureSnapshot,
                desktopDeviceId,
                SnapshotMode: SnapshotCaptureMode.Both),
            Json);
        Assert.Equal(HttpStatusCode.PaymentRequired, preLicenseSnap.StatusCode);

        // 2. B2B School Contract & Voucher Issuance (UC25)
        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest(
                    "THPT-CHUYEN-KHTN",
                    "Trường THPT Chuyên KHTN",
                    "Hà Nội",
                    "cntt@chuyenkhtn.edu.vn",
                    TotalPurchasedSeats: 100,
                    ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(9),
                    AllowLiveSnapshotFeature: true),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var orgResp = await anon.SendAsync(createOrgReq);
        Assert.Equal(HttpStatusCode.OK, orgResp.StatusCode);
        var schoolOrg = (await orgResp.Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json))!;

        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add(
            SchoolAdminAuthenticationDefaults.HeaderName,
            schoolOrg.SchoolAdminApiKey);

        var voucherBatch = (await (await schoolAdmin.PostAsJsonAsync(
                "/v1/school-admin/vouchers/batch",
                new IssueVoucherBatchRequest("single_use", 5, "12A1"),
                Json))
            .Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json))!;
        var voucherCode = voucherBatch.Vouchers[0].VoucherCode;
        Assert.StartsWith("EDU-SCH-", voucherCode);

        // 3. Parent Mobile redeems EDU-SCH-* voucher -> unlocks all Pro entitlements (UC26)
        var redeemResp = await mobile.PostAsJsonAsync(
            "/v1/billing/redeem-voucher",
            new RedeemVoucherRequest(voucherCode.ToLowerInvariant().Replace("-", " ")),
            Json);
        Assert.Equal(HttpStatusCode.OK, redeemResp.StatusCode);
        var redeemed = (await redeemResp.Content.ReadFromJsonAsync<RedeemVoucherResponse>(Json))!;
        Assert.Equal("Trường THPT Chuyên KHTN", redeemed.SchoolName);
        Assert.Equal("12A1", redeemed.ClassLabel);
        Assert.Contains(EntitlementCodes.LiveSnapshot, redeemed.Subscription.Entitlements);
        Assert.Contains(EntitlementCodes.AdvancedAttentionAi, redeemed.Subscription.Entitlements);

        var seatSummary = (await schoolAdmin.GetFromJsonAsync<SchoolSeatSummaryDto>(
            "/v1/school-admin/seats/summary",
            Json))!;
        Assert.Equal(1, seatSummary.ActivatedSeatsCount);
        Assert.Equal(99, seatSummary.RemainingSeatsCount);

        // 4. Desktop fetches & cryptographically verifies Ed25519 Offline License Lease (#186 / #189)
        var leaseDto = (await desktop.GetFromJsonAsync<LicenseLeaseResponseDto>("/v1/license/lease", Json))!;
        Assert.StartsWith("eflic_v1.", leaseDto.SignedToken);
        var devPublicKey = Convert.FromBase64String(Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64);
        var verifiedLease = Ed25519LicenseTokenVerifier.VerifyAndParse(
            leaseDto.SignedToken,
            devPublicKey,
            familyId,
            desktopDeviceId,
            DateTimeOffset.UtcNow.AddDays(3));
        Assert.True(verifiedLease.IsValid);
        Assert.Equal("Trường THPT Chuyên KHTN", verifiedLease.Payload!.SchoolOrganizationName);
        Assert.Contains(EntitlementCodes.LiveSnapshot, verifiedLease.Payload.Entitlements);

        // 5. Track A: Desktop syncs Iris Gaze & Yawn metrics + drowsy alert; Mobile reads reports (#185)
        var now = DateTimeOffset.UtcNow;
        var vnZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, vnZone).DateTime);
        var studySessionId = Guid.NewGuid();

        var syncBatch = new SyncBatchRequest(
        [
            new SyncEventDto(
                "p9-e2e-summary-1",
                ContractSyncEventType.DailySummary,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    localDate = localToday.ToString("yyyy-MM-dd"),
                    timeZoneId = "Asia/Ho_Chi_Minh",
                    generatedAtUtc = now,
                    sessionsCount = 1,
                    activeSeconds = 3600,
                    studySeconds = 3200,
                    idleSeconds = 400,
                    onlineClassSeconds = 1800,
                    monitoringEligibleSeconds = 3600,
                    monitoredSeconds = 3500,
                    focusedSeconds = 2900,
                    distractedSeconds = 360,
                    absentSeconds = 60,
                    drowsySeconds = 180,
                    yawnCount = 4,
                    gazeDistractedSeconds = 240,
                    blockedAttempts = 2,
                    attentionPercent = 82.9,
                    coveragePercent = 97.2,
                })),
            new SyncEventDto(
                "p9-e2e-session-1",
                ContractSyncEventType.SessionActivityReport,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    sessionId = studySessionId,
                    localDate = localToday.ToString("yyyy-MM-dd"),
                    startedAtUtc = now.AddHours(-1),
                    endedAtUtc = now,
                    status = "completed",
                    trigger = "schedule",
                    trackedSeconds = 3600,
                    yawnCount = 4,
                    drowsySeconds = 180,
                    gazeDistractedSeconds = 240,
                    apps = new[] { new { name = "Zoom.exe", seconds = 1800 } },
                    websites = new[] { new { name = "olm.vn", seconds = 1400 } },
                    appsTruncated = false,
                    websitesTruncated = false,
                })),
            new SyncEventDto(
                "p9-e2e-alert-1",
                ContractSyncEventType.AttentionAlert,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    kind = "drowsy",
                    reason = "frequent_yawning",
                    localDate = localToday.ToString("yyyy-MM-dd"),
                    startedAtUtc = now.AddMinutes(-5),
                    durationSeconds = 180,
                })),
        ]);

        var syncResp = await desktop.PostAsJsonAsync("/v1/sync/events", syncBatch, Json);
        Assert.Equal(HttpStatusCode.OK, syncResp.StatusCode);
        var syncResult = (await syncResp.Content.ReadFromJsonAsync<SyncBatchResponse>(Json))!;
        Assert.All(syncResult.Results, r => Assert.Equal(SyncEventResultStatus.Applied, r.Status));

        var dailyReports = (await mobile.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={localToday:yyyy-MM-dd}&to={localToday:yyyy-MM-dd}",
            Json))!;
        var todayReport = Assert.Single(dailyReports);
        Assert.Equal(4, todayReport.YawnCount);
        Assert.Equal(240, todayReport.GazeDistractedSeconds);
        Assert.Equal(180, todayReport.DrowsySeconds);

        var sessionDetail = (await mobile.GetFromJsonAsync<SessionReportDetailDto>(
            $"/v1/reports/sessions/{studySessionId:D}",
            Json))!;
        Assert.Equal(4, sessionDetail.YawnCount);
        Assert.Equal(240, sessionDetail.GazeDistractedSeconds);
        Assert.Equal(180, sessionDetail.DrowsySeconds);

        // 6. Track B: Zero-Knowledge E2EE Live Snapshot + Windows Service Filter + Burn-on-Read (#191–#193)
        var (mobileX25519Priv, mobileX25519Pub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        var mobilePubBase64 = Convert.ToBase64String(mobileX25519Pub);
        var regKeyResp = await mobile.PutAsJsonAsync(
            "/v1/devices/me/snapshot-key",
            new RegisterSnapshotKeyRequest(mobilePubBase64),
            Json);
        Assert.Equal(HttpStatusCode.OK, regKeyResp.StatusCode);

        var familyKeys = (await desktop.GetFromJsonAsync<DeviceSnapshotKeysResponse>(
            "/v1/devices/snapshot-keys",
            Json))!;
        var pinnedMobileKey = Assert.Single(familyKeys.Devices, k => k.DeviceId == mobileDeviceId);
        Assert.Equal(
            SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(mobileX25519Pub),
            pinnedMobileKey.KeyFingerprintSha256);

        var createSnapCmdResp = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                ContractCommandKind.CaptureSnapshot,
                desktopDeviceId,
                SnapshotMode: SnapshotCaptureMode.Both),
            Json);
        Assert.Equal(HttpStatusCode.Created, createSnapCmdResp.StatusCode);
        var createdSnapCmd = (await createSnapCmdResp.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        // Session 0 Windows Service polling ?kind=protection MUST NOT swallow capture_snapshot!
        var serviceProtectionPoll = await desktop.GetAsync("/v1/commands/pending?wait=0&kind=protection");
        Assert.Equal(HttpStatusCode.NoContent, serviceProtectionPoll.StatusCode);

        // Interactive WPF Student Session polling ?kind=snapshot receives capture_snapshot immediately!
        var interactiveSnapshotPoll = await desktop.GetAsync("/v1/commands/pending?wait=0&kind=snapshot");
        Assert.Equal(HttpStatusCode.OK, interactiveSnapshotPoll.StatusCode);
        var deliveredSnapCmd = (await interactiveSnapshotPoll.Content.ReadFromJsonAsync<CommandDto>(Json))!;
        Assert.Equal(createdSnapCmd.Id, deliveredSnapCmd.Id);

        var originalScreenJpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0xAA, 0xBB, 0xCC, 0xFF, 0xD9 };
        var manifest = new SnapshotPayloadManifestDto(
            deliveredSnapCmd.Id,
            DateTimeOffset.UtcNow,
            SnapshotCaptureMode.Both,
            SnapshotPartStatuses.Ok,
            Convert.ToBase64String(originalScreenJpeg),
            1280,
            720,
            SnapshotPartStatuses.CameraBusyOnlineClass,
            null,
            null,
            null);

        var encryptedEnvelope = SnapshotEnvelopeCrypto.EncryptManifest(
            manifest,
            mobileX25519Pub,
            familyId,
            desktopDeviceId,
            mobileDeviceId,
            deliveredSnapCmd.ExpiresAtUtc.ToUnixTimeSeconds());

        using var blobContent = new ByteArrayContent(encryptedEnvelope);
        blobContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var uploadResp = await desktop.PutAsync($"/v1/snapshots/{deliveredSnapCmd.Id:D}/blob", blobContent);
        Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);

        var reportOkResp = await desktop.PostAsJsonAsync(
            $"/v1/commands/{deliveredSnapCmd.Id:D}/result",
            new ReportCommandResultRequest(ContractCommandOutcome.Succeeded, SnapshotCommandResultCodes.Ok),
            Json);
        Assert.Equal(HttpStatusCode.OK, reportOkResp.StatusCode);
        var completedCmd = (await reportOkResp.Content.ReadFromJsonAsync<CommandDto>(Json))!;
        Assert.Equal(ContractCommandStatus.Succeeded, completedCmd.Status);
        Assert.NotNull(completedCmd.PayloadReadyAtUtc);

        // 7. INV-B2B-01: SchoolAdminKey MUST be rejected (401/403) from reading family reports AND E2EE snapshots!
        using var schoolIntruder = factory.CreateClient();
        schoolIntruder.DefaultRequestHeaders.Add(
            SchoolAdminAuthenticationDefaults.HeaderName,
            schoolOrg.SchoolAdminApiKey);
        schoolIntruder.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", schoolOrg.SchoolAdminApiKey);

        var schoolDailyAttempt = await schoolIntruder.GetAsync(
            $"/v1/reports/daily?from={localToday:yyyy-MM-dd}&to={localToday:yyyy-MM-dd}");
        Assert.True(schoolDailyAttempt.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var schoolSnapshotAttempt = await schoolIntruder.GetAsync(
            $"/v1/snapshots/{deliveredSnapCmd.Id:D}/blob");
        Assert.True(schoolSnapshotAttempt.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        // 8. Atomic Burn-on-Read (INV-SNAP-02): First download by requesting mobile succeeds; second returns 404!
        var firstDownload = await mobile.GetAsync($"/v1/snapshots/{deliveredSnapCmd.Id:D}/blob");
        Assert.Equal(HttpStatusCode.OK, firstDownload.StatusCode);
        var downloadedCiphertext = await firstDownload.Content.ReadAsByteArrayAsync();

        var decryptedManifest = SnapshotEnvelopeCrypto.DecryptManifest(
            downloadedCiphertext,
            mobileX25519Priv,
            deliveredSnapCmd.Id,
            familyId,
            desktopDeviceId,
            mobileDeviceId,
            deliveredSnapCmd.ExpiresAtUtc.ToUnixTimeSeconds());
        Assert.Equal(originalScreenJpeg, Convert.FromBase64String(decryptedManifest.ScreenJpegBase64!));
        Assert.Equal(SnapshotPartStatuses.CameraBusyOnlineClass, decryptedManifest.WebcamStatus);

        var secondDownload = await mobile.GetAsync($"/v1/snapshots/{deliveredSnapCmd.Id:D}/blob");
        Assert.Equal(HttpStatusCode.NotFound, secondDownload.StatusCode);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CloudDbContext>();
            Assert.Equal(0, await verifyDb.EncryptedSnapshots.CountAsync());
        }

        // 9. INV-PRIV-01: Unconditional XÓA family deletion wipes all family data & revokes tokens
        using var deleteReq = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new { confirmation = "XÓA" }, options: Json),
        };
        var deleteResp = await mobile.SendAsync(deleteReq);
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);

        var postDeleteReport = await mobile.GetAsync(
            $"/v1/reports/daily?from={localToday:yyyy-MM-dd}&to={localToday:yyyy-MM-dd}");
        Assert.True(postDeleteReport.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        await using (var postDeleteScope = factory.Services.CreateAsyncScope())
        {
            var postDb = postDeleteScope.ServiceProvider.GetRequiredService<CloudDbContext>();
            Assert.Equal(0, await postDb.DailySummaries.Where(d => d.FamilyId == familyId).CountAsync());
            Assert.Equal(0, await postDb.SessionReports.Where(s => s.FamilyId == familyId).CountAsync());
            Assert.Equal(0, await postDb.DeviceSnapshotKeys.Where(k => k.FamilyId == familyId).CountAsync());
            Assert.Equal(0, await postDb.EncryptedSnapshots.Where(e => e.FamilyId == familyId).CountAsync());
        }
    }

    private static HttpClient CreateBearerClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
