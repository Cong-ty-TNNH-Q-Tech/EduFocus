using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class CloudSecurityHardeningTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const string PeerIpHeader = "X-Test-Peer-Ip";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Pre_auth_guard_blocks_malformed_and_random_bearer_floods_before_database_queries()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var interceptor = new DeviceTokenQueryCountingInterceptor();

        await using var factory = new CloudApiFactory(
            connectionString,
            new Dictionary<string, string>
            {
                ["RateLimiting:InvalidAuthPerMinute"] = "3",
                ["RateLimiting:PreAuthRequestsPerMinute"] = "50",
            },
            services =>
            {
                services.AddTransient<IStartupFilter, PeerIpInjectionStartupFilter>();
                services.RemoveAll<DbContextOptions<CloudDbContext>>();
                services.AddDbContext<CloudDbContext>(options =>
                    options.UseSqlite(connectionString)
                        .AddInterceptors(new SqlitePragmaInterceptor(), interceptor));
            });

        // Create a valid paired desktop on a separate legitimate IP.
        using var setupClient = factory.CreateClient();
        setupClient.DefaultRequestHeaders.Add(PeerIpHeader, "203.0.113.99");
        var createResponse = await setupClient.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var session = (await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        // 1. Malformed Bearer tokens must be rejected at pre-auth without touching DeviceTokens in SQLite.
        var baselineQueries = interceptor.DeviceTokenSelectCount;
        using var malformedClient = factory.CreateClient();
        malformedClient.DefaultRequestHeaders.Add(PeerIpHeader, "203.0.113.50");
        malformedClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "not-a-valid-edufocus-token");

        var malformedResponse = await malformedClient.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.Unauthorized, malformedResponse.StatusCode);
        Assert.Equal(baselineQueries, interceptor.DeviceTokenSelectCount);

        // 2. Random well-formed efd_* tokens hit SQLite up to InvalidAuthPerMinute (3),
        //    then subsequent flood requests are short-circuited with 429 and 0 DB queries.
        for (var i = 0; i < 3; i++)
        {
            var (randomToken, _) = DeviceTokenService.Create(DeviceKind.Desktop);
            using var attemptClient = factory.CreateClient();
            attemptClient.DefaultRequestHeaders.Add(PeerIpHeader, "203.0.113.51");
            attemptClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", randomToken);

            var attemptResponse = await attemptClient.GetAsync("/v1/link/status");
            Assert.Equal(HttpStatusCode.Unauthorized, attemptResponse.StatusCode);
        }

        var queriesAfterBudgetSpent = interceptor.DeviceTokenSelectCount;
        Assert.Equal(baselineQueries + 3, queriesAfterBudgetSpent);

        for (var i = 0; i < 5; i++)
        {
            var (randomToken, _) = DeviceTokenService.Create(DeviceKind.Desktop);
            using var floodClient = factory.CreateClient();
            floodClient.DefaultRequestHeaders.Add(PeerIpHeader, "203.0.113.51");
            floodClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", randomToken);

            var floodResponse = await floodClient.GetAsync("/v1/link/status");
            Assert.Equal(HttpStatusCode.TooManyRequests, floodResponse.StatusCode);
            Assert.True(floodResponse.Headers.RetryAfter?.Delta > TimeSpan.Zero);
            var error = await floodResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
            Assert.Equal("rate_limited", error!.Error.Code);
        }

        Assert.Equal(queriesAfterBudgetSpent, interceptor.DeviceTokenSelectCount);

        // 3. Legitimate device from another IP continues working without disruption.
        using var legitimateDesktop = factory.CreateClient();
        legitimateDesktop.DefaultRequestHeaders.Add(PeerIpHeader, "203.0.113.99");
        legitimateDesktop.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.DesktopToken);
        var linkResponse = await legitimateDesktop.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.OK, linkResponse.StatusCode);
    }

    [Fact]
    public async Task Trusted_proxy_forwarded_headers_enable_hsts_and_per_client_rate_limits_while_untrusted_peers_cannot_spoof()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new ProductionProxyCloudFactory(
            connectionString,
            new Dictionary<string, string?>
            {
                ["Cloud:PublicBaseUrl"] = "https://cloud.edufocus.test",
                ["Cloud:TrustForwardedHeaders"] = "true",
                ["Cloud:ForwardLimit"] = "1",
                ["RateLimiting:PreAuthRequestsPerMinute"] = "2",
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://cloud.edufocus.test"),
            AllowAutoRedirect = false,
        });

        // Trusted Docker bridge peer (dual-stack IPv4-mapped IPv6 ::ffff:172.18.0.2)
        // forwarding HTTPS for client A (198.51.100.10).
        using var reqA1 = CreateForwardedRequest("/v1/", "::ffff:172.18.0.2", "198.51.100.10", "https");
        using var resA1 = await client.SendAsync(reqA1);
        Assert.Equal(HttpStatusCode.OK, resA1.StatusCode);
        Assert.True(resA1.Headers.TryGetValues("Strict-Transport-Security", out var hstsValues));
        var hsts = string.Join(";", hstsValues);
        Assert.Contains("max-age=31536000", hsts, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("includeSubDomains", hsts, StringComparison.OrdinalIgnoreCase);

        using var reqA2 = CreateForwardedRequest("/v1/", "::ffff:172.18.0.2", "198.51.100.10", "https");
        using var resA2 = await client.SendAsync(reqA2);
        Assert.Equal(HttpStatusCode.OK, resA2.StatusCode);

        using var reqA3 = CreateForwardedRequest("/v1/", "::ffff:172.18.0.2", "198.51.100.10", "https");
        using var resA3 = await client.SendAsync(reqA3);
        Assert.Equal(HttpStatusCode.TooManyRequests, resA3.StatusCode);

        // Client B (198.51.100.11) behind the SAME Caddy container IP has its own isolated quota.
        using var reqB1 = CreateForwardedRequest("/v1/", "::ffff:172.18.0.2", "198.51.100.11", "https");
        using var resB1 = await client.SendAsync(reqB1);
        Assert.Equal(HttpStatusCode.OK, resB1.StatusCode);

        // Untrusted external peer (198.51.100.200) spoofing different X-Forwarded-For values
        // on every request must be ignored and throttled under its real socket IP.
        using var spoof1 = CreateForwardedRequest("/v1/", "198.51.100.200", "203.0.113.1", "https");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(spoof1)).StatusCode);

        using var spoof2 = CreateForwardedRequest("/v1/", "198.51.100.200", "203.0.113.2", "https");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(spoof2)).StatusCode);

        using var spoof3 = CreateForwardedRequest("/v1/", "198.51.100.200", "203.0.113.3", "https");
        using var spoofRes3 = await client.SendAsync(spoof3);
        Assert.Equal(HttpStatusCode.TooManyRequests, spoofRes3.StatusCode);
    }

    [Fact]
    public async Task Desktop_cannot_revoke_parent_mobile_even_with_legacy_admin_scope_but_can_self_revoke()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();

        var createResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var session = (await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(
                session.Code,
                "Parent Phone",
                "android",
                "1.0.0",
                session.SessionId.ToString("D"),
                "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claim = (await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json))!;

        Guid desktopDeviceId;
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var desktopDevice = await db.Devices
                .AsNoTracking()
                .SingleAsync(d => d.FamilyId == claim.FamilyId && d.Kind == DeviceKind.Desktop);
            desktopDeviceId = desktopDevice.Id;

            var desktopTokenRow = await db.DeviceTokens
                .SingleAsync(t => t.DeviceId == desktopDeviceId && t.RevokedAtUtc == null);
            Assert.Equal(DeviceScopes.Desktop, desktopTokenRow.Scopes);
            Assert.DoesNotContain(DeviceScopes.FamilyAdmin, desktopTokenRow.Scopes, StringComparison.Ordinal);

            // Simulate an upgraded database whose pre-#173 desktop token still carried family:admin.
            desktopTokenRow.Scopes = "sync,family:admin,control";
            await db.SaveChangesAsync();
        }

        using var desktop = factory.CreateClient();
        desktop.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.DesktopToken);

        using var mobile = factory.CreateClient();
        mobile.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", claim.MobileToken);

        // Even with legacy family:admin scope, desktop must receive 403 when attempting to revoke mobile.
        var forbidRevokeMobile = await desktop.DeleteAsync($"/v1/devices/{claim.DeviceId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidRevokeMobile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/v1/link/status")).StatusCode);

        // Rotating the legacy desktop token drops family:admin automatically.
        var rotateResponse = await desktop.PostAsync("/v1/devices/token/rotate", null);
        Assert.Equal(HttpStatusCode.OK, rotateResponse.StatusCode);
        var rotated = (await rotateResponse.Content.ReadFromJsonAsync<RotateDeviceTokenResponse>(Json))!;

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var activeDesktopToken = await db.DeviceTokens
                .AsNoTracking()
                .SingleAsync(t => t.DeviceId == desktopDeviceId && t.RevokedAtUtc == null);
            Assert.Equal(DeviceScopes.Desktop, activeDesktopToken.Scopes);
        }

        using var rotatedDesktop = factory.CreateClient();
        rotatedDesktop.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", rotated.Token);

        // Desktop can still revoke its own device ID (self-unlink after local parent PIN check).
        var selfRevokeById = await rotatedDesktop.DeleteAsync($"/v1/devices/{desktopDeviceId}");
        Assert.Equal(HttpStatusCode.OK, selfRevokeById.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rotatedDesktop.GetAsync("/v1/link/status")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/v1/link/status")).StatusCode);
    }

    private static HttpRequestMessage CreateForwardedRequest(
        string path,
        string peerIp,
        string forwardedFor,
        string forwardedProto)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation(PeerIpHeader, peerIp);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", forwardedProto);
        return request;
    }

    private sealed class PeerIpInjectionStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((context, middlewareNext) =>
                {
                    var rawPeerIp = context.Request.Headers[PeerIpHeader].ToString();
                    if (!string.IsNullOrWhiteSpace(rawPeerIp) && IPAddress.TryParse(rawPeerIp, out var ip))
                    {
                        context.Connection.RemoteIpAddress = ip;
                    }

                    return middlewareNext();
                });

                next(app);
            };
    }

    private sealed class DeviceTokenQueryCountingInterceptor : DbCommandInterceptor
    {
        private int _deviceTokenSelectCount;

        public int DeviceTokenSelectCount => Volatile.Read(ref _deviceTokenSelectCount);

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            CountIfDeviceTokenLookup(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CountIfDeviceTokenLookup(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void CountIfDeviceTokenLookup(string? sql)
        {
            if (!string.IsNullOrEmpty(sql)
                && sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("\"DeviceTokens\"", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _deviceTokenSelectCount);
            }
        }
    }

    private sealed class ProductionProxyCloudFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?> settings)
        : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config =>
            {
                config.AddInMemoryCollection(BuildOverrides());
            });

            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            foreach (var (key, value) in BuildOverrides())
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddTransient<IStartupFilter, PeerIpInjectionStartupFilter>();
            });
        }

        private Dictionary<string, string?> BuildOverrides()
        {
            var overrides = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Sqlite"] = connectionString,
                ["EDUFOCUS_CLOUD_PUBLIC_URL"] = "",
                ["EDUFOCUS_CLOUD_AUTO_MIGRATE"] = "false",
                ["Jobs:Enabled"] = "false",
                ["Push:Enabled"] = "false",
                ["Push:WebSocketEnabled"] = "false",
            };

            foreach (var (key, value) in settings)
            {
                overrides[key] = value;
            }

            return overrides;
        }
    }
}
