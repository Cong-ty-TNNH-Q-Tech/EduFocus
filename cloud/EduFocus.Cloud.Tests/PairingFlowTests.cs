using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class PairingFlowTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Pair_claim_link_rotate_and_revoke()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();

        var invalidTimeZone = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", TimeZoneId: "Mars/Olympus"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidTimeZone.StatusCode);
        Assert.Equal(
            "invalid_time_zone",
            (await invalidTimeZone.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        var createResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.1.0", "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var session = await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        Assert.NotNull(session);
        Assert.Equal(8, session.Code.Length);
        Assert.StartsWith("efd_", session.DesktopToken);
        Assert.Equal("https://cloud.test", session.CloudBaseUrl);
        Assert.Contains($"c={session.Code}", session.PairingUri);
        Assert.True(session.ExpiresAtUtc > DateTimeOffset.UtcNow);

        using var desktop = CreateAuthenticatedClient(factory, session.DesktopToken);

        var unauthorized = await anonymous.GetAsync($"/v1/pairing/sessions/{session.SessionId}");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(
            "unauthorized",
            (await unauthorized.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        var pendingResponse = await desktop.GetAsync($"/v1/pairing/sessions/{session.SessionId}");
        Assert.Equal(HttpStatusCode.OK, pendingResponse.StatusCode);
        var pendingJson = await pendingResponse.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":\"pending\"", pendingJson);

        var malformedClaim = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest("!!!", "Parent phone", "android"));
        Assert.Equal(HttpStatusCode.Gone, malformedClaim.StatusCode);

        var claimCode = session.Code.ToLowerInvariant();
        var claimCodeWithSeparator = claimCode[..4] + "-" + claimCode[4..];
        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(
                claimCodeWithSeparator,
                "Parent phone",
                "android",
                "0.1.0",
                session.SessionId.ToString("D"),
                "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claim = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.NotNull(claim);
        Assert.StartsWith("efm_", claim.MobileToken);
        Assert.Equal("Student PC", claim.DesktopName);
        Assert.Equal("Asia/Ho_Chi_Minh", claim.TimeZoneId);

        var reused = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session.Code, "Other phone", "android"));
        Assert.Equal(HttpStatusCode.Gone, reused.StatusCode);
        Assert.Equal(
            "pairing_unavailable",
            (await reused.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        var claimed = await desktop.GetFromJsonAsync<PairingSessionStatusResponse>(
            $"/v1/pairing/sessions/{session.SessionId}", Json);
        Assert.Equal(PairingSessionStatus.Claimed, claimed!.Status);
        Assert.Equal("Parent phone", claimed.MobileDeviceName);
        Assert.Equal(claim.DeviceId, claimed.MobileDeviceId);

        using var mobile = CreateAuthenticatedClient(factory, claim.MobileToken);
        var link = await mobile.GetFromJsonAsync<LinkStatusResponse>("/v1/link/status", Json);
        Assert.NotNull(link);
        Assert.True(link.Linked);
        Assert.Equal(claim.FamilyId, link.FamilyId);
        Assert.Equal(2, link.Devices.Count);

        var rotateResponse = await mobile.PostAsync("/v1/devices/token/rotate", null);
        Assert.Equal(HttpStatusCode.OK, rotateResponse.StatusCode);
        var rotated = await rotateResponse.Content.ReadFromJsonAsync<RotateDeviceTokenResponse>(Json);
        Assert.NotNull(rotated);
        Assert.NotEqual(claim.MobileToken, rotated.Token);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await mobile.GetAsync("/v1/link/status")).StatusCode);

        using var rotatedMobile = CreateAuthenticatedClient(factory, rotated.Token);
        Assert.Equal(HttpStatusCode.OK, (await rotatedMobile.GetAsync("/v1/link/status")).StatusCode);

        // Desktop cannot revoke a parent mobile phone (#173).
        var desktopRevokeMobile = await desktop.DeleteAsync($"/v1/devices/{claim.DeviceId}");
        Assert.Equal(HttpStatusCode.Forbidden, desktopRevokeMobile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rotatedMobile.GetAsync("/v1/link/status")).StatusCode);

        // Parent mobile can revoke devices in the family (including self-revoke).
        var revokeResponse = await rotatedMobile.DeleteAsync($"/v1/devices/{claim.DeviceId}");
        Assert.Equal(HttpStatusCode.OK, revokeResponse.StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await rotatedMobile.GetAsync("/v1/link/status")).StatusCode);
    }

    [Fact]
    public async Task Session_status_is_scoped_to_the_creating_desktop()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();

        var firstResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        var first = (await firstResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;
        var secondResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Other PC", "windows"));
        var second = (await secondResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        using var secondDesktop = CreateAuthenticatedClient(factory, second.DesktopToken);
        var otherSession = await secondDesktop.GetAsync($"/v1/pairing/sessions/{first.SessionId}");
        Assert.Equal(HttpStatusCode.NotFound, otherSession.StatusCode);
    }

    [Fact]
    public async Task Delete_self_revokes_token_and_cancels_unclaimed_pairing_session()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();

        var createResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        var session = (await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        using var desktop = CreateAuthenticatedClient(factory, session.DesktopToken);
        var revokeSelf = await desktop.DeleteAsync("/v1/devices/self");
        Assert.Equal(HttpStatusCode.OK, revokeSelf.StatusCode);

        // Token is immediately invalid
        Assert.Equal(HttpStatusCode.Unauthorized, (await desktop.GetAsync("/v1/link/status")).StatusCode);

        // Unclaimed pairing code can no longer be claimed
        var claimAttempt = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session.Code, "Parent phone", "android", SessionId: session.SessionId.ToString("D")));
        Assert.NotEqual(HttpStatusCode.OK, claimAttempt.StatusCode);
    }

    [Fact]
    public async Task Existing_family_pairing_preserves_family_and_enforces_MaxMobileDevices_MaxDesktopDevices_and_anti_trial_reset()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();

        // 1. Initial PC + Mom's Phone pairing with InstallationId anchor:
        const string installationId = "desktop-install-anchor-001";
        var s1 = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1", "windows", "2.4.0", "Asia/Ho_Chi_Minh", installationId)))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        Assert.NotNull(s1);

        var momClaim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(s1!.Code, "Điện thoại Mẹ", "android", SessionId: s1.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.NotNull(momClaim);

        // 2. Linked Desktop creates a 2nd pairing code using its Bearer token -> preserves exact FamilyId & DesktopToken!
        using var desktop1 = CreateAuthenticatedClient(factory, s1.DesktopToken);
        var s2Res = await desktop1.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1", "windows", "2.4.0", "Asia/Ho_Chi_Minh", installationId));
        Assert.Equal(HttpStatusCode.OK, s2Res.StatusCode);
        var s2 = await s2Res.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        Assert.Equal(s1.DesktopToken, s2!.DesktopToken);

        var dadClaim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(s2.Code, "Điện thoại Bố", "android", SessionId: s2.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.Equal(momClaim!.FamilyId, dadClaim!.FamilyId);

        // 3. Add 3rd phone with synthetic Android GMT+07:00 TimeZoneId (Trial MaxMobileDevices = 3) -> succeeds 200 OK instead of 400 invalid_time_zone!
        var s3 = await (await desktop1.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1", "windows")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var phone3ClaimRes = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(
                s3!.Code,
                "Máy tính bảng Phụ huynh",
                "android",
                SessionId: s3.SessionId.ToString("D"),
                TimeZoneId: "GMT+07:00"));
        Assert.Equal(HttpStatusCode.OK, phone3ClaimRes.StatusCode);

        var s4Blocked = await desktop1.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1", "windows"));
        Assert.Equal(HttpStatusCode.Conflict, s4Blocked.StatusCode);
        var s4Err = await s4Blocked.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("device_limit_reached", s4Err!.Error.Code);

        // 4a. Mobile token calling POST /v1/pairing/sessions directly is rejected with 403 Forbidden (no phantom Desktop created).
        using var momClient = CreateAuthenticatedClient(factory, momClaim.MobileToken);
        var phantomBlocked = await momClient.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Phantom PC", "windows"));
        Assert.Equal(HttpStatusCode.Forbidden, phantomBlocked.StatusCode);

        // 4b. Mom's phone adopts standalone PC #2 and PC #3 via authenticated POST /v1/pairing/claim (MaxDesktopDevices = 3),
        // preserving Mom's existing FamilyId, DeviceId, and MobileToken, then 4th PC adoption is blocked with 409 device_limit_reached!
        for (var pcIdx = 2; pcIdx <= 3; pcIdx++)
        {
            var standalonePc = await (await anonymous.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest($"PC Học tập {pcIdx}", "windows")))
                .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
            Assert.NotNull(standalonePc);

            var adoptRes = await momClient.PostAsJsonAsync(
                "/v1/pairing/claim",
                new ClaimPairingRequest(standalonePc!.Code, "Điện thoại Mẹ", "android", SessionId: standalonePc.SessionId.ToString("D")));
            Assert.Equal(HttpStatusCode.OK, adoptRes.StatusCode);
            var adopted = await adoptRes.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
            Assert.NotNull(adopted);
            Assert.Equal(momClaim.FamilyId, adopted!.FamilyId);
            Assert.Equal(momClaim.DeviceId, adopted.DeviceId);
            Assert.Equal(momClaim.MobileToken, adopted.MobileToken);
        }

        var standalonePc4 = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 4", "windows")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var pc4Blocked = await momClient.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(standalonePc4!.Code, "Điện thoại Mẹ", "android", SessionId: standalonePc4.SessionId.ToString("D")));
        Assert.Equal(HttpStatusCode.Conflict, pc4Blocked.StatusCode);
        Assert.Equal("device_limit_reached", (await pc4Blocked.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        // 4c. Revoking Phone #3 frees 1 Mobile slot, and if Mom accidentally scans a new "Add phone" QR from Desktop #1
        // with her ALREADY-LINKED phone, ClaimAsync handles it idempotently without creating a duplicate Mobile device row!
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var thirdMobile = await db.Devices
                .Where(d => d.FamilyId == momClaim.FamilyId && d.Kind == EduFocus.Cloud.Data.Entities.DeviceKind.Mobile && d.Id != momClaim.DeviceId && d.Id != dadClaim.DeviceId)
                .SingleAsync();
            thirdMobile.RevokedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var sameFamSession = await (await desktop1.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1", "windows")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var idempotentRes = await momClient.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(sameFamSession!.Code, "Điện thoại Mẹ (Quét lại)", "android", SessionId: sameFamSession.SessionId.ToString("D")));
        Assert.Equal(HttpStatusCode.OK, idempotentRes.StatusCode);
        var idempotentClaim = await idempotentRes.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.Equal(momClaim.FamilyId, idempotentClaim!.FamilyId);
        Assert.Equal(momClaim.DeviceId, idempotentClaim.DeviceId);

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var activeMobiles = await db.Devices
                .CountAsync(d => d.FamilyId == momClaim.FamilyId && d.Kind == EduFocus.Cloud.Data.Entities.DeviceKind.Mobile && d.RevokedAtUtc == null);
            Assert.Equal(2, activeMobiles);
        }

        // 5. Anti-trial-reset: backdate the installation anchor by 20 days, delete the old family, and re-pair the same PC.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            await db.CloudAuditLogs
                .Where(a => a.Action == EduFocus.Cloud.Api.Billing.FamilyEntitlementEvaluator.PairingInstallationAnchorAction)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.CreatedAtUtc, DateTimeOffset.UtcNow.AddDays(-20)));
        }

        var resetSession = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 1 (Re-pair)", "windows", "2.4.0", "Asia/Ho_Chi_Minh", installationId)))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var resetClaim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(resetSession!.Code, "Điện thoại Mẹ", "android", SessionId: resetSession.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        using var resetMobile = CreateAuthenticatedClient(factory, resetClaim!.MobileToken);
        var subStatus = await resetMobile.GetFromJsonAsync<EduFocus.Cloud.Contracts.Billing.FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.NotNull(subStatus);
        Assert.Equal(EduFocus.Cloud.Contracts.Billing.SubscriptionStatusCode.Expired, subStatus!.Status);
        Assert.Empty(subStatus.Entitlements);
    }

    [Fact]
    public async Task Trial_anchor_survives_api_restart_retention_cleanup_and_cross_family_adoption()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        const string expiredInstallId = "desktop-install-restart-adopt-001";

        // 1. First API process instance records the installation anchor without any explicit Cloud:PairingCodeHmacKey:
        await using (var firstFactory = new CloudApiFactory(connectionString))
        {
            using var anon1 = firstFactory.CreateClient();
            var initial = await anon1.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest("PC Cũ", "windows", "2.4.0", "Asia/Ho_Chi_Minh", expiredInstallId));
            Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        }

        // Backdate all audit logs (including PairingInstallationAnchor) by 400 days (older than CloudAuditDays = 365):
        var fourHundredDaysAgo = DateTimeOffset.UtcNow.AddDays(-400);
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            await db.CloudAuditLogs.ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAtUtc, fourHundredDaysAgo));
        }

        // 2. Second API process instance (simulating daily backup.sh container restart) runs retention cleanup AND re-evaluates trial:
        await using var secondFactory = new CloudApiFactory(connectionString);
        await using (var scope = secondFactory.Services.CreateAsyncScope())
        {
            var maintenance = scope.ServiceProvider.GetRequiredService<EduFocus.Cloud.Api.Jobs.CloudMaintenanceService>();
            await maintenance.RunAsync(CancellationToken.None);
        }

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            // Regular 400-day-old audit logs are purged, while PairingInstallationAnchor MUST be preserved!
            Assert.False(await db.CloudAuditLogs.AnyAsync(a => a.Action == "PairingCreated"));
            Assert.True(await db.CloudAuditLogs.AnyAsync(
                a => a.Action == EduFocus.Cloud.Api.Billing.FamilyEntitlementEvaluator.PairingInstallationAnchorAction));
        }

        // 3. Create a brand-new caller Family (fresh PC-A + Mom Phone), then have Mom adopt the expired-anchor PC-B via POST /v1/pairing/claim:
        using var anon2 = secondFactory.CreateClient();
        var freshPc = await (await anon2.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Mới Tinh", "windows", "2.4.0", "Asia/Ho_Chi_Minh", "fresh-install-999")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var freshClaim = await (await anon2.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(freshPc!.Code, "Điện thoại Phụ huynh", "android", SessionId: freshPc.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        var expiredShellPc = await (await anon2.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Cũ Đã Hết Hạn", "windows", "2.4.0", "Asia/Ho_Chi_Minh", expiredInstallId)))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);

        using var parentClient = CreateAuthenticatedClient(secondFactory, freshClaim!.MobileToken);
        var adoptRes = await parentClient.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(expiredShellPc!.Code, "Điện thoại Phụ huynh", "android", SessionId: expiredShellPc.SessionId.ToString("D")));
        Assert.Equal(HttpStatusCode.OK, adoptRes.StatusCode);

        // The adopting family inherits TrialInheritedAnchor from the expired PC and cannot launder a fresh 14-day trial!
        var subAfterAdopt = await parentClient.GetFromJsonAsync<EduFocus.Cloud.Contracts.Billing.FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.NotNull(subAfterAdopt);
        Assert.Equal(EduFocus.Cloud.Contracts.Billing.SubscriptionStatusCode.Expired, subAfterAdopt!.Status);
        Assert.Empty(subAfterAdopt.Entitlements);
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task ResetDatabaseAsync(string connectionString) =>
        TestDatabase.ResetAsync(connectionString);
}
