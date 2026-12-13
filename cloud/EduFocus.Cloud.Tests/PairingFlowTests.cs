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

        // 4. Mom's phone adds PC #2 and PC #3 (MaxDesktopDevices = 3), then 4th PC is blocked with 409 device_limit_reached!
        using var momClient = CreateAuthenticatedClient(factory, momClaim.MobileToken);
        for (var pcIdx = 2; pcIdx <= 3; pcIdx++)
        {
            var pcRes = await momClient.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest($"PC Học tập {pcIdx}", "windows"));
            Assert.Equal(HttpStatusCode.OK, pcRes.StatusCode);
        }

        var pc4Blocked = await momClient.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC Học tập 4", "windows"));
        Assert.Equal(HttpStatusCode.Conflict, pc4Blocked.StatusCode);
        Assert.Equal("device_limit_reached", (await pc4Blocked.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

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

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task ResetDatabaseAsync(string connectionString) =>
        TestDatabase.ResetAsync(connectionString);
}
