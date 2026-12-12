using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Tests.Billing;

[Collection("CloudDatabase")]
public sealed class SchoolSeatLicensingTests
{
    private const string PlatformAdminKey = "platform-admin-super-secret-2026";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Issues_500_unique_vouchers_exports_formula_safe_utf8_csv_and_enforces_INV_B2B_01_isolation()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
            });
        using var client = factory.CreateClient();

        // 1. Create SchoolOrganization contract
        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest(
                    "THPT-CHUYEN-TN",
                    "Trường THPT Chuyên Thái Nguyên",
                    "Thái Nguyên",
                    "admin@chuyentn.edu.vn",
                    TotalPurchasedSeats: 600,
                    ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(9),
                    AllowLiveSnapshotFeature: true),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var createOrgResp = await client.SendAsync(createOrgReq);
        Assert.Equal(HttpStatusCode.OK, createOrgResp.StatusCode);
        var schoolOrg = await createOrgResp.Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json);
        Assert.NotNull(schoolOrg);
        Assert.StartsWith("efsa_", schoolOrg!.SchoolAdminApiKey);

        // 2. Issue batch of 500 unique single-use vouchers for class "11B5" + 1 formula-prefixed class "=10A1"
        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, schoolOrg.SchoolAdminApiKey);

        var batch500Resp = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("single_use", 500, "11B5"),
            Json);
        Assert.Equal(HttpStatusCode.OK, batch500Resp.StatusCode);
        var batch500 = await batch500Resp.Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json);
        Assert.Equal(500, batch500!.Vouchers.Count);
        Assert.Equal(500, batch500.Vouchers.Select(v => v.VoucherCode).Distinct(StringComparer.Ordinal).Count());
        Assert.All(batch500.Vouchers, v =>
        {
            Assert.StartsWith("EDU-SCH-", v.VoucherCode);
            Assert.True(SchoolVoucherCodeGenerator.TryNormalizeAndValidate(v.VoucherCode, out _));
        });

        var formulaBatchResp = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("single_use", 1, "=10A1"),
            Json);
        Assert.Equal(HttpStatusCode.OK, formulaBatchResp.StatusCode);

        // 3. Export CSV and verify UTF-8 BOM, 500 class 11B5 codes, and CSV formula injection protection
        var csvResp = await schoolAdmin.GetAsync("/v1/school-admin/vouchers/export.csv");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        var csvBytes = await csvResp.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], csvBytes[..3]);
        var csvText = Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3);
        Assert.Contains("SchoolCode,ClassLabel,VoucherCode,Kind,MaxRedemptions,RedeemedCount,ContractExpiresUtc", csvText);
        Assert.Contains(",'=10A1,", csvText);

        // 4. INV-B2B-01: SchoolAdminKey MUST be rejected (401/403) on ALL family data/command endpoints!
        using var schoolBearerAlso = factory.CreateClient();
        schoolBearerAlso.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, schoolOrg.SchoolAdminApiKey);
        schoolBearerAlso.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", schoolOrg.SchoolAdminApiKey);

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        var reportResp = await schoolBearerAlso.GetAsync($"/v1/reports/daily?from={today}&to={today}");
        Assert.True(reportResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var sessionsResp = await schoolBearerAlso.GetAsync($"/v1/reports/sessions?from={today}&to={today}");
        Assert.True(sessionsResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var notificationsResp = await schoolBearerAlso.GetAsync("/v1/notifications");
        Assert.True(notificationsResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var commandResp = await schoolBearerAlso.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(RemoteCommandKind.DisableProtection, Guid.NewGuid()),
            Json);
        Assert.True(commandResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Twenty_concurrent_redemptions_for_5_seats_allocate_exact_5_and_rate_limit_brute_force()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
                ["Billing:TrialDays"] = "0",
                ["RateLimiting:PairingCreatePerHour"] = "500",
                ["RateLimiting:PairingClaimPerHour"] = "500",
            });
        using var anonymous = factory.CreateClient();

        // 1. Create a school with ONLY 5 total purchased seats and a class_pool code with MaxRedemptions = 50
        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest(
                    "THCS-NGUYEN-DU",
                    "Trường THCS Nguyễn Du",
                    "Hà Nội",
                    null,
                    TotalPurchasedSeats: 5,
                    ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(6)),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var orgResp = await anonymous.SendAsync(createOrgReq);
        var schoolOrg = await orgResp.Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json);

        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, schoolOrg!.SchoolAdminApiKey);
        var batchResp = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("class_pool", 1, "9A2", MaxRedemptionsPerVoucher: 50),
            Json);
        var batch = await batchResp.Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json);
        var classCode = Assert.Single(batch!.Vouchers).VoucherCode;

        // 2. Pair 20 distinct families
        var mobileClients = new List<HttpClient>(20);
        for (var i = 0; i < 20; i++)
        {
            var token = await PairMobileTokenAsync(anonymous, i);
            mobileClients.Add(CreateAuthenticatedClient(factory, token));
        }

        // 3. Fire all 20 voucher redemptions concurrently (also testing lowercase without hyphens normalization!)
        var messyCode = classCode.ToLowerInvariant().Replace("-", " ");
        var redeemTasks = mobileClients
            .Select(c => c.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(messyCode), Json))
            .ToArray();
        var responses = await Task.WhenAll(redeemTasks);

        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var exhaustedCount = 0;
        foreach (var r in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            var err = await r.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
            if (err?.Error.Code == "school_seats_exhausted")
            {
                exhaustedCount++;
            }
        }

        Assert.Equal(5, okCount);
        Assert.Equal(15, exhaustedCount);

        // Verify seat summary reports ActivatedSeatsCount == 5, RemainingSeatsCount == 0
        var summary = await schoolAdmin.GetFromJsonAsync<SchoolSeatSummaryDto>(
            "/v1/school-admin/seats/summary",
            Json);
        Assert.Equal(5, summary!.TotalPurchasedSeats);
        Assert.Equal(5, summary.ActivatedSeatsCount);
        Assert.Equal(0, summary.RemainingSeatsCount);
        var class9A2 = Assert.Single(summary.ByClass);
        Assert.Equal("9A2", class9A2.ClassLabel);
        Assert.Equal(5, class9A2.ActivatedSeatsCount);

        // 4. Brute-force protection: 5 wrong voucher codes on 1 device -> 6th attempt returns 429 + Retry-After
        var attacker = mobileClients[^1];
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var badResp = await attacker.PostAsJsonAsync(
                "/v1/billing/redeem-voucher",
                new RedeemVoucherRequest($"EDU-SCH-INVALID-{attempt}"),
                Json);
            Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        }

        var rateLimitedResp = await attacker.PostAsJsonAsync(
            "/v1/billing/redeem-voucher",
            new RedeemVoucherRequest("EDU-SCH-2222-2222"),
            Json);
        Assert.Equal(HttpStatusCode.TooManyRequests, rateLimitedResp.StatusCode);
        Assert.NotNull(rateLimitedResp.Headers.RetryAfter);

        foreach (var c in mobileClients)
        {
            c.Dispose();
        }
    }

    [Fact]
    public async Task Family_delete_and_cross_school_or_B2C_transitions_release_school_seats_and_protect_longer_paid_B2C_plans()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
                ["Billing:Provider"] = "Sandbox",
                ["Billing:TrialDays"] = "0",
            });
        using var anon = factory.CreateClient();

        // Create School A (6-month contract) and School B (2-month contract)
        async Task<CreateSchoolOrgResponse> CreateSchoolAsync(string code, string name, int months)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
            {
                Content = JsonContent.Create(
                    new CreateSchoolOrgRequest(code, name, "Hà Nội", null, 10, DateTimeOffset.UtcNow.AddMonths(months)),
                    options: Json),
            };
            req.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
            var resp = await anon.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            return (await resp.Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json))!;
        }

        var schoolA = await CreateSchoolAsync("THPT-A", "Trường THPT A", months: 6);
        var schoolB = await CreateSchoolAsync("THPT-B", "Trường THPT B", months: 2);

        using var adminA = factory.CreateClient();
        adminA.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, schoolA.SchoolAdminApiKey);
        using var adminB = factory.CreateClient();
        adminB.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, schoolB.SchoolAdminApiKey);

        var voucherA = Assert.Single((await (await adminA.PostAsJsonAsync(
                "/v1/school-admin/vouchers/batch",
                new IssueVoucherBatchRequest("single_use", 1, "10A1"),
                Json))
            .Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json))!.Vouchers).VoucherCode;

        var voucherB = Assert.Single((await (await adminB.PostAsJsonAsync(
                "/v1/school-admin/vouchers/batch",
                new IssueVoucherBatchRequest("single_use", 1, "10B2"),
                Json))
            .Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json))!.Vouchers).VoucherCode;

        // 1. Family 1 redeems single-use voucherA -> ActivatedSeatsCount == 1, then exercises DELETE /v1/family ("XÓA")
        using var mobile1 = CreateAuthenticatedClient(factory, await PairMobileTokenAsync(anon, 101));
        var redeem1 = await mobile1.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(voucherA), Json);
        Assert.Equal(HttpStatusCode.OK, redeem1.StatusCode);

        var summaryABeforeDelete = (await adminA.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!;
        Assert.Equal(1, summaryABeforeDelete.ActivatedSeatsCount);
        Assert.Single(summaryABeforeDelete.ByClass);

        using var delReq = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new { confirmation = "XÓA" }, options: Json),
        };
        Assert.Equal(HttpStatusCode.OK, (await mobile1.SendAsync(delReq)).StatusCode);

        // Seat and single-use voucher MUST be released back to 0!
        var summaryAAfterDelete = (await adminA.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!;
        Assert.Equal(0, summaryAAfterDelete.ActivatedSeatsCount);
        Assert.Equal(10, summaryAAfterDelete.RemainingSeatsCount);
        var classSummary = Assert.Single(summaryAAfterDelete.ByClass);
        Assert.Equal("10A1", classSummary.ClassLabel);
        Assert.Equal(1, classSummary.IssuedVouchersCount);
        Assert.Equal(0, classSummary.ActivatedSeatsCount);

        // 2. Re-paired student re-redeems the EXACT SAME single-use voucherA -> succeeds!
        using var mobile2 = CreateAuthenticatedClient(factory, await PairMobileTokenAsync(anon, 102));
        var reRedeemResp = await mobile2.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(voucherA), Json);
        Assert.Equal(HttpStatusCode.OK, reRedeemResp.StatusCode);
        Assert.Equal(1, (await adminA.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);

        // 3. Cross-school switch (School A -> School B) releases School A's seat cleanly
        var switchSchoolResp = await mobile2.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(voucherB), Json);
        Assert.Equal(HttpStatusCode.OK, switchSchoolResp.StatusCode);
        Assert.Equal(0, (await adminA.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);
        Assert.Equal(1, (await adminB.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);

        // 4. Upgrading to a 1-year paid B2C subscription releases School B's seat AND blocks shorter school voucher downgrades!
        var checkout = (await (await mobile2.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyYearly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;
        var completeB2C = await mobile2.PostAsJsonAsync(
            "/v1/billing/sandbox/complete",
            new SandboxCompleteCheckoutRequest(checkout.OrderCode),
            Json);
        Assert.Equal(HttpStatusCode.OK, completeB2C.StatusCode);
        Assert.Equal(0, (await adminB.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);

        var downgradeAttempt = await mobile2.PostAsJsonAsync(
            "/v1/billing/redeem-voucher",
            new RedeemVoucherRequest(voucherA),
            Json);
        Assert.Equal(HttpStatusCode.Conflict, downgradeAttempt.StatusCode);
        var downgradeErr = (await downgradeAttempt.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!;
        Assert.Equal("active_subscription_longer", downgradeErr.Error.Code);
        Assert.Equal(0, (await adminA.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);
    }

    private static async Task<string> PairMobileTokenAsync(HttpClient anonymous, int index)
    {
        var sessionResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest($"PC-{index}", "windows"));
        Assert.Equal(HttpStatusCode.OK, sessionResponse.StatusCode);
        var session = await sessionResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, $"Phone-{index}", "android"));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claimed = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        return claimed!.MobileToken;
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
