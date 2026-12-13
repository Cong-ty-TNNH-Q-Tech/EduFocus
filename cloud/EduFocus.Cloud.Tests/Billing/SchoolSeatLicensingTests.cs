using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RemoteCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;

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

    [Fact]
    public async Task Pre_auth_guard_throttles_school_and_platform_admin_keys_and_enforces_contract_status_and_family_admin_billing()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
                ["RateLimiting:InvalidAuthPerMinute"] = "3",
            },
            services => services.AddTransient<IStartupFilter, TestIpStartupFilter>());

        // 1. Brute-force X-School-Admin-Key WITHOUT Authorization header is throttled after 3 invalid attempts
        using (var attackerSchool = factory.CreateClient())
        {
            attackerSchool.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.71");
            attackerSchool.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, "not-an-efsa-key");
            Assert.Equal(HttpStatusCode.Unauthorized, (await attackerSchool.GetAsync("/v1/school-admin/seats/summary")).StatusCode);

            for (var i = 0; i < 2; i++)
            {
                var (randomKey, _) = SchoolAdminKeyGenerator.Create();
                attackerSchool.DefaultRequestHeaders.Remove(SchoolAdminAuthenticationDefaults.HeaderName);
                attackerSchool.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, randomKey);
                Assert.Equal(HttpStatusCode.Unauthorized, (await attackerSchool.GetAsync("/v1/school-admin/seats/summary")).StatusCode);
            }

            var (fourthKey, _) = SchoolAdminKeyGenerator.Create();
            attackerSchool.DefaultRequestHeaders.Remove(SchoolAdminAuthenticationDefaults.HeaderName);
            attackerSchool.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, fourthKey);
            var throttled = await attackerSchool.GetAsync("/v1/school-admin/seats/summary");
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        }

        // 2. Brute-force X-Platform-Admin-Key on POST /v1/school-admin/organizations is ALSO throttled after 3 failed attempts
        using (var attackerPlatform = factory.CreateClient())
        {
            attackerPlatform.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.72");
            attackerPlatform.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, "wrong-platform-secret");
            var body = new CreateSchoolOrgRequest("THPT-TEST", "Test School", null, null, 10, DateTimeOffset.UtcNow.AddMonths(3));

            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await attackerPlatform.PostAsJsonAsync("/v1/school-admin/organizations", body, Json)).StatusCode);
            }

            var throttledPlatform = await attackerPlatform.PostAsJsonAsync("/v1/school-admin/organizations", body, Json);
            Assert.Equal(HttpStatusCode.TooManyRequests, throttledPlatform.StatusCode);
        }

        // 3. Legitimate school admin: IssueVoucherBatchAsync rejects past RedeemExpiresAtUtc, Suspended school (403), and Expired contract (410)
        using var legitClient = factory.CreateClient();
        legitClient.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.73");
        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest("THPT-CONTRACT-CHECK", "Trường Kiểm Tra Hợp Đồng", null, null, 20, DateTimeOffset.UtcNow.AddMonths(3)),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var org = (await (await legitClient.SendAsync(createOrgReq)).Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json))!;

        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.74");
        schoolAdmin.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, org.SchoolAdminApiKey);

        var pastRedeemResp = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("single_use", 1, "10A1", RedeemExpiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5)),
            Json);
        Assert.Equal(HttpStatusCode.BadRequest, pastRedeemResp.StatusCode);

        await using (var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>())
        {
            await db.SchoolOrganizations
                .Where(o => o.SchoolCode == "THPT-CONTRACT-CHECK")
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, SchoolOrganizationStatus.Suspended));
        }

        var suspendedBatch = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("single_use", 5, "10A1"),
            Json);
        Assert.Equal(HttpStatusCode.Forbidden, suspendedBatch.StatusCode);
        Assert.Equal("school_suspended", (await suspendedBatch.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        await using (var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>())
        {
            await db.SchoolOrganizations
                .Where(o => o.SchoolCode == "THPT-CONTRACT-CHECK")
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, SchoolOrganizationStatus.Active)
                    .SetProperty(o => o.ContractExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        var expiredBatch = await schoolAdmin.PostAsJsonAsync(
            "/v1/school-admin/vouchers/batch",
            new IssueVoucherBatchRequest("single_use", 5, "10A1"),
            Json);
        Assert.Equal(HttpStatusCode.Gone, expiredBatch.StatusCode);
        Assert.Equal("school_contract_expired", (await expiredBatch.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        // 4. Billing mutation endpoints enforce FamilyAdmin + DeviceKind.Mobile (rejecting Desktop tokens and non-admin mobile tokens)
        var pairResp = await legitClient.PostAsJsonAsync("/v1/pairing/sessions", new CreatePairingSessionRequest("PC-Auth", "windows"));
        var pairSession = (await pairResp.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;
        var claimResp = await legitClient.PostAsJsonAsync("/v1/pairing/claim", new ClaimPairingRequest(pairSession.Code, "Phone-Auth", "android"));
        var claimed = (await claimResp.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json))!;

        string readOnlyMobileToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var desktopDev = await db.Devices.SingleAsync(d => d.FamilyId == claimed.FamilyId && d.Kind == DeviceKind.Desktop);
            var desktopTok = await db.DeviceTokens.SingleAsync(t => t.DeviceId == desktopDev.Id && t.RevokedAtUtc == null);
            desktopTok.Scopes = "sync,read,family:admin,control";

            var (rawRoMobile, hashRoMobile) = DeviceTokenService.Create(DeviceKind.Mobile);
            readOnlyMobileToken = rawRoMobile;
            db.DeviceTokens.Add(new DeviceToken
            {
                Id = Guid.NewGuid(),
                DeviceId = claimed.DeviceId,
                TokenHash = hashRoMobile,
                Scopes = "read,prefs",
                CreatedAtUtc = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        using var desktopClient = CreateAuthenticatedClient(factory, pairSession.DesktopToken);
        desktopClient.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.75");
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await desktopClient.PostAsJsonAsync("/v1/billing/checkout", new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly), Json)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await desktopClient.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest("EDU-SCH-AAAA-BBBB"), Json)).StatusCode);

        using var roMobileClient = CreateAuthenticatedClient(factory, readOnlyMobileToken);
        roMobileClient.DefaultRequestHeaders.Add("X-Test-Ip", "198.51.100.76");
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await roMobileClient.PostAsJsonAsync("/v1/billing/checkout", new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly), Json)).StatusCode);
    }

    [Fact]
    public async Task Buying_monthly_B2C_on_9_month_school_voucher_never_stacks_onto_released_school_contract_and_protects_cancelled_or_manual_grant_plans()
    {
        const string webhookSecret = "issue215-payos-secret-key-2026-edufocus";
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
                ["Billing:PayOsWebhookSecret"] = webhookSecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anon = factory.CreateClient();

        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest(
                    "THPT-ISSUE-215",
                    "Trường THPT Kiểm Chứng 215",
                    "Hà Nội",
                    null,
                    TotalPurchasedSeats: 10,
                    ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(9),
                    AllowLiveSnapshotFeature: false),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var org = (await (await anon.SendAsync(createOrgReq)).Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json))!;

        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, org.SchoolAdminApiKey);

        var issuedBatch = (await (await schoolAdmin.PostAsJsonAsync(
                "/v1/school-admin/vouchers/batch",
                new IssueVoucherBatchRequest("single_use", 2, "11A1"),
                Json))
            .Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json))!;
        var singleUseCode = issuedBatch.Vouchers[0].VoucherCode;
        var secondCode = issuedBatch.Vouchers[1].VoucherCode;

        // Revoke secondCode and verify seat summary excludes revoked vouchers from IssuedVouchersCount
        await using (var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>())
        {
            await db.SchoolVouchers
                .Where(v => v.VoucherCode == secondCode)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.RevokedAtUtc, DateTimeOffset.UtcNow));
        }

        var preSummary = (await schoolAdmin.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!;
        Assert.Equal(1, Assert.Single(preSummary.ByClass).IssuedVouchersCount);

        // 1. Family 1 redeems 9-month single-use school voucher, then buys a 1-month B2C Monthly plan (49,000 VND)
        using var mobile1 = CreateAuthenticatedClient(factory, await PairMobileTokenAsync(anon, 2151));
        Assert.Equal(
            HttpStatusCode.OK,
            (await mobile1.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(singleUseCode), Json)).StatusCode);

        var checkout = (await (await mobile1.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

        var paidAt = DateTimeOffset.UtcNow;
        var webhookBody = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "payos-215-no-stack", 49000, "PAID", paidAt),
            Json);
        var sig = Convert.ToHexStringLower(
            System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(webhookSecret), webhookBody));
        using var webhookReq = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
        {
            Content = new ByteArrayContent(webhookBody),
        };
        webhookReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        webhookReq.Headers.Add("X-PayOS-Signature", sig);
        using var webhookResp = await anon.SendAsync(webhookReq);
        Assert.Equal(HttpStatusCode.OK, webhookResp.StatusCode);

        // School seat released back to 0, AND B2C Monthly period MUST be ~1 month from paidAt (NEVER 9+1 = 10 months!)
        var postSummary = (await schoolAdmin.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!;
        Assert.Equal(0, postSummary.ActivatedSeatsCount);

        var b2cStatus = (await mobile1.GetFromJsonAsync<FamilySubscriptionStatusDto>("/v1/billing/subscription", Json))!;
        Assert.Equal(SubscriptionPlanCodes.B2CFamilyMonthly, b2cStatus.PlanCode);
        Assert.Equal(SubscriptionSourceCode.VietQrPayOs, b2cStatus.Source);
        Assert.InRange((b2cStatus.CurrentPeriodEndUtc!.Value - paidAt).TotalDays, 28, 32);

        // 2. Cancelled (non-renewing) paid B2C subscription and ManualGrant with 11 months remaining reject 9-month school voucher
        await using (var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>())
        {
            var sub = await db.FamilySubscriptions.SingleAsync(s => s.FamilyId == b2cStatus.FamilyId);
            sub.PlanCode = SubscriptionPlanCodes.B2CFamilyYearly;
            sub.Status = FamilySubscriptionStatus.Cancelled;
            sub.Source = FamilySubscriptionSource.VietQrPayOs;
            sub.CurrentPeriodEndUtc = DateTimeOffset.UtcNow.AddMonths(11);
            await db.SaveChangesAsync();
        }

        var cancelledDowngrade = await mobile1.PostAsJsonAsync(
            "/v1/billing/redeem-voucher",
            new RedeemVoucherRequest(singleUseCode),
            Json);
        Assert.Equal(HttpStatusCode.Conflict, cancelledDowngrade.StatusCode);
        Assert.Equal(
            "active_subscription_longer",
            (await cancelledDowngrade.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        await using (var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>())
        {
            var sub = await db.FamilySubscriptions.SingleAsync(s => s.FamilyId == b2cStatus.FamilyId);
            sub.Status = FamilySubscriptionStatus.Active;
            sub.Source = FamilySubscriptionSource.ManualGrant;
            await db.SaveChangesAsync();
        }

        var manualGrantDowngrade = await mobile1.PostAsJsonAsync(
            "/v1/billing/redeem-voucher",
            new RedeemVoucherRequest(singleUseCode),
            Json);
        Assert.Equal(HttpStatusCode.Conflict, manualGrantDowngrade.StatusCode);
        Assert.Equal(0, (await schoolAdmin.GetFromJsonAsync<SchoolSeatSummaryDto>("/v1/school-admin/seats/summary", Json))!.ActivatedSeatsCount);
    }

    [Fact]
    public async Task Concurrent_webhook_upgrade_and_family_delete_never_double_decrement_school_seats_or_voucher_counts()
    {
        const string webhookSecret = "issue215-race-secret-key-2026-edufocus";
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PlatformAdminApiKey"] = PlatformAdminKey,
                ["Billing:PayOsWebhookSecret"] = webhookSecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anon = factory.CreateClient();

        using var createOrgReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
        {
            Content = JsonContent.Create(
                new CreateSchoolOrgRequest(
                    "THPT-RACE-215",
                    "Trường THPT Đua Tranh 215",
                    "Hà Nội",
                    null,
                    TotalPurchasedSeats: 10,
                    ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(6)),
                options: Json),
        };
        createOrgReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, PlatformAdminKey);
        var org = (await (await anon.SendAsync(createOrgReq)).Content.ReadFromJsonAsync<CreateSchoolOrgResponse>(Json))!;

        using var schoolAdmin = factory.CreateClient();
        schoolAdmin.DefaultRequestHeaders.Add(SchoolAdminAuthenticationDefaults.HeaderName, org.SchoolAdminApiKey);

        var classCode = Assert.Single((await (await schoolAdmin.PostAsJsonAsync(
                "/v1/school-admin/vouchers/batch",
                new IssueVoucherBatchRequest("class_pool", 1, "10C1", MaxRedemptionsPerVoucher: 20),
                Json))
            .Content.ReadFromJsonAsync<IssueVoucherBatchResponse>(Json))!.Vouchers).VoucherCode;

        // Baseline family keeps ActivatedSeatsCount >= 1 so any double-decrement on the racing family is observable (would drop 2 -> 0 instead of 2 -> 1)!
        using var baselineMobile = CreateAuthenticatedClient(factory, await PairMobileTokenAsync(anon, 2150));
        Assert.Equal(
            HttpStatusCode.OK,
            (await baselineMobile.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(classCode), Json)).StatusCode);

        for (var round = 0; round < 6; round++)
        {
            using var racingMobile = CreateAuthenticatedClient(factory, await PairMobileTokenAsync(anon, 2160 + round));
            Assert.Equal(
                HttpStatusCode.OK,
                (await racingMobile.PostAsJsonAsync("/v1/billing/redeem-voucher", new RedeemVoucherRequest(classCode), Json)).StatusCode);

            var checkout = (await (await racingMobile.PostAsJsonAsync(
                    "/v1/billing/checkout",
                    new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                    Json))
                .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

            var webhookBody = JsonSerializer.SerializeToUtf8Bytes(
                new PayOsWebhookPayload(checkout.OrderCode, $"payos-race-{round}", 49000, "PAID", DateTimeOffset.UtcNow),
                Json);
            var sig = Convert.ToHexStringLower(
                System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(webhookSecret), webhookBody));

            async Task<HttpResponseMessage> SendWebhookAsync()
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
                {
                    Content = new ByteArrayContent(webhookBody),
                };
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                req.Headers.Add("X-PayOS-Signature", sig);
                return await anon.SendAsync(req);
            }

            async Task<HttpResponseMessage> SendDeleteFamilyAsync()
            {
                using var req = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
                {
                    Content = JsonContent.Create(new { confirmation = "XÓA" }, options: Json),
                };
                return await racingMobile.SendAsync(req);
            }

            var results = await Task.WhenAll(SendWebhookAsync(), SendDeleteFamilyAsync());
            foreach (var res in results)
            {
                Assert.NotEqual(HttpStatusCode.InternalServerError, res.StatusCode);
                res.Dispose();
            }

            await using var db = factory.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<CloudDbContext>();
            var orgRow = await db.SchoolOrganizations.AsNoTracking().SingleAsync(o => o.Id == org.SchoolId);
            var voucherRow = await db.SchoolVouchers.AsNoTracking().SingleAsync(v => v.SchoolOrganizationId == org.SchoolId);
            var actualAllocations = await db.SchoolSeatAllocations.CountAsync(a => a.SchoolOrganizationId == org.SchoolId);

            Assert.Equal(1, actualAllocations);
            Assert.Equal(1, orgRow.ActivatedSeatsCount);
            Assert.Equal(1, voucherRow.RedeemedCount);
        }
    }

    private sealed class TestIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((ctx, middlewareNext) =>
                {
                    if (ctx.Request.Headers.TryGetValue("X-Test-Ip", out var raw)
                        && IPAddress.TryParse(raw.ToString(), out var ip))
                    {
                        ctx.Connection.RemoteIpAddress = ip;
                    }

                    return middlewareNext();
                });
                next(app);
            };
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
