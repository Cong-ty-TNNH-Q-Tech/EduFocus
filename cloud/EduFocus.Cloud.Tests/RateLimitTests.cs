using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class RateLimitTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Pairing_create_is_rate_limited_per_client()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);

        await using var factory = new CloudApiFactory(connectionString, new Dictionary<string, string>
        {
            ["RateLimiting:PairingCreatePerHour"] = "2",
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < 2; i++)
        {
            var allowed = await client.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest($"PC {i}", "windows"));
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var limited = await client.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("PC 3", "windows"));

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        var body = await limited.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("rate_limited", body!.Error.Code);
    }

    [Fact]
    public void Token_key_partitions_authenticated_requests_by_verified_device_id()
    {
        var deviceId = Guid.NewGuid().ToString();
        var identity = new ClaimsIdentity(
            [new Claim("device_id", deviceId)],
            DeviceAuthenticationDefaults.Scheme);
        var context = ContextWithAuth($"Bearer ignored-token-value", IPAddress.Parse("203.0.113.10"));
        context.User = new ClaimsPrincipal(identity);

        Assert.Equal($"device:{deviceId}", RateLimitSetup.TokenKey(context));
    }

    [Fact]
    public void Token_key_partitions_school_admin_requests_by_school_org_id()
    {
        var schoolId = Guid.NewGuid().ToString();
        var identity = new ClaimsIdentity(
            [new Claim(SchoolAdminAuthenticationDefaults.SchoolIdClaim, schoolId)],
            SchoolAdminAuthenticationDefaults.Scheme);
        var context = ContextWithAuth(string.Empty, IPAddress.Parse("203.0.113.15"));
        context.User = new ClaimsPrincipal(identity);

        Assert.Equal($"school:{schoolId}", RateLimitSetup.TokenKey(context));
    }

    [Theory]
    [InlineData("")]
    [InlineData("x-random-header")]
    [InlineData("Bearer not-a-valid-device-token")]
    [InlineData("Bearer efd_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public void Unauthenticated_or_forged_authorization_headers_share_client_ip_partition(string header)
    {
        var key = RateLimitSetup.TokenKey(ContextWithAuth(header, IPAddress.Parse("203.0.113.10")));
        Assert.Equal("anonymous:203.0.113.10", key);
    }

    [Fact]
    public async Task School_admin_http_pipeline_partitions_two_schools_sharing_same_ip_independently_and_preserves_b2b_isolation()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);

        const string platformAdminKey = "unit-test-platform-admin-key-2026-secure";
        await using var factory = new CloudApiFactory(connectionString, new Dictionary<string, string>
        {
            ["RateLimiting:RequestsPerMinute"] = "3",
            ["Billing:PlatformAdminApiKey"] = platformAdminKey,
        });
        using var client = factory.CreateClient();

        async Task<string> CreateSchoolKeyAsync(string code, string name)
        {
            using var createReq = new HttpRequestMessage(HttpMethod.Post, "/v1/school-admin/organizations")
            {
                Content = JsonContent.Create(
                    new EduFocus.Cloud.Contracts.Billing.CreateSchoolOrgRequest(
                        code,
                        name,
                        "Hà Nội",
                        $"{code.ToLowerInvariant()}@school.edu.vn",
                        TotalPurchasedSeats: 50,
                        ContractExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(6),
                        AllowLiveSnapshotFeature: true),
                    options: Json),
            };
            createReq.Headers.Add(SchoolAdminAuthenticationDefaults.PlatformHeaderName, platformAdminKey);
            var createRes = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
            var dto = await createRes.Content.ReadFromJsonAsync<EduFocus.Cloud.Contracts.Billing.CreateSchoolOrgResponse>(Json);
            return dto!.SchoolAdminApiKey;
        }

        var keyA = await CreateSchoolKeyAsync("THPT-A", "THPT Chuyên A");
        var keyB = await CreateSchoolKeyAsync("THPT-B", "THPT Chuyên B");

        // School A consumes all 3 permits in its school:{idA} bucket from the shared client IP.
        for (var i = 0; i < 3; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/v1/school-admin/seats/summary");
            req.Headers.Add(SchoolAdminAuthenticationDefaults.HeaderName, keyA);
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        using (var reqA3 = new HttpRequestMessage(HttpMethod.Get, "/v1/school-admin/seats/summary"))
        {
            reqA3.Headers.Add(SchoolAdminAuthenticationDefaults.HeaderName, keyA);
            var resA3 = await client.SendAsync(reqA3);
            Assert.Equal(HttpStatusCode.TooManyRequests, resA3.StatusCode);
        }

        // School B sharing the exact same client IP gets its own school:{idB} bucket and succeeds!
        using (var reqB1 = new HttpRequestMessage(HttpMethod.Get, "/v1/school-admin/seats/summary"))
        {
            reqB1.Headers.Add(SchoolAdminAuthenticationDefaults.HeaderName, keyB);
            var resB1 = await client.SendAsync(reqB1);
            Assert.Equal(HttpStatusCode.OK, resB1.StatusCode);
        }

        // INV-B2B-01: X-School-Admin-Key on family endpoints must NEVER authenticate as a family user.
        using (var crossReq = new HttpRequestMessage(HttpMethod.Get, "/v1/link/status"))
        {
            crossReq.Headers.Add(SchoolAdminAuthenticationDefaults.HeaderName, keyA);
            var crossRes = await client.SendAsync(crossReq);
            Assert.Equal(HttpStatusCode.Unauthorized, crossRes.StatusCode);
        }
    }

    [Fact]
    public async Task Invalid_webhook_signatures_are_throttled_by_PreAuthGuardMiddleware_and_PreAuthGuardState_sweep_is_thread_safe()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);

        await using var factory = new CloudApiFactory(connectionString, new Dictionary<string, string>
        {
            ["RateLimiting:InvalidAuthPerMinute"] = "3",
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
            {
                Content = JsonContent.Create(new { orderCode = 12345, providerTransactionId = "tx-bad", status = "PAID" }),
            };
            req.Headers.Add("X-PayOS-Signature", "0000000000000000000000000000000000000000000000000000000000000000");
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        // 4th invalid webhook signature from the same IP is blocked at PreAuthGuardMiddleware before hitting SQLite!
        using (var blockedReq = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
        {
            Content = JsonContent.Create(new { orderCode = 12345, providerTransactionId = "tx-bad-4", status = "PAID" }),
        })
        {
            blockedReq.Headers.Add("X-PayOS-Signature", "0000000000000000000000000000000000000000000000000000000000000000");
            var blockedRes = await client.SendAsync(blockedReq);
            Assert.Equal(HttpStatusCode.TooManyRequests, blockedRes.StatusCode);
        }

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var auditWrites = await db.CloudAuditLogs
                .CountAsync(a => a.Action == "BillingWebhookInvalidSignature");
            Assert.Equal(3, auditWrites);
        }

        // Thread-safe MaybeSweep + RecordInvalidAuthAndCheckExceeded race verification across 1,000+ operations:
        using var guardState = new PreAuthGuardState(new EduFocus.Cloud.Api.Options.RateLimitOptions
        {
            InvalidAuthPerMinute = 2,
            PreAuthRequestsPerMinute = 5000,
        });
        await Parallel.ForEachAsync(Enumerable.Range(0, 600), async (idx, _) =>
        {
            var ip = idx % 8 == 0 ? "198.51.100.77" : $"198.51.100.{idx % 200}";
            guardState.RecordInvalidAuthAndCheckExceeded(ip, out var _);
            guardState.IsInvalidAuthBlocked(ip, out var _);
            await Task.Yield();
        });
        Assert.True(guardState.IsInvalidAuthBlocked("198.51.100.77", out _));
    }

    private static DefaultHttpContext ContextWithAuth(string header, IPAddress? ip = null)
    {
        var context = new DefaultHttpContext();
        if (!string.IsNullOrEmpty(header))
        {
            context.Request.Headers.Authorization = header;
        }
        context.Connection.RemoteIpAddress = ip ?? IPAddress.Loopback;
        return context;
    }
}
