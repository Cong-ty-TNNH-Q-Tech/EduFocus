using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Commands;
using EduFocus.Cloud.Api.Pairing;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Family;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Push;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ContractCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;
using ContractSyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class CloudP3HardeningTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const string P256dh = "BAne4XPEmYu3KTOfxo4SXY2xZ3fRLQQ6QANsm9tBChPE2BifuZZqNZJIGf_kWIzIeGXB95zCJvAHNjR3-sOVZaw";
    private const string Auth = "AAAAAAAAAAAAAAAAAAAAAA";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Push_registrations_enforce_unique_device_and_active_endpoint_indexes_at_schema_level()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);

        var familyId = Guid.NewGuid();
        var mobileA = Guid.NewGuid();
        var mobileB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.Families.Add(new Family { Id = familyId, CreatedAtUtc = now, TimeZoneId = "Asia/Ho_Chi_Minh" });
            db.Devices.AddRange(
                new Device { Id = mobileA, FamilyId = familyId, Kind = DeviceKind.Mobile, DisplayName = "Phone A", Platform = "android", CreatedAtUtc = now },
                new Device { Id = mobileB, FamilyId = familyId, Kind = DeviceKind.Mobile, DisplayName = "Phone B", Platform = "android", CreatedAtUtc = now });
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = Guid.NewGuid(),
                DeviceId = mobileA,
                Endpoint = "https://push.example.com/sub/shared",
                P256dh = P256dh,
                Auth = Auth,
                Platform = "android",
                UpdatedAtUtc = now,
            });
            await db.SaveChangesAsync();
        }

        // Duplicate DeviceId must fail UX_PushRegistrations_DeviceId.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = Guid.NewGuid(),
                DeviceId = mobileA,
                Endpoint = "https://push.example.com/sub/other",
                P256dh = P256dh,
                Auth = Auth,
                Platform = "android",
                UpdatedAtUtc = now,
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Duplicate active Endpoint across two devices must fail UX_PushRegistrations_Endpoint_Active.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = Guid.NewGuid(),
                DeviceId = mobileB,
                Endpoint = "https://push.example.com/sub/shared",
                P256dh = P256dh,
                Auth = Auth,
                Platform = "android",
                UpdatedAtUtc = now,
                InvalidatedAtUtc = null,
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Invalidated historical Endpoint row is permitted by the partial unique index.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = Guid.NewGuid(),
                DeviceId = mobileB,
                Endpoint = "https://push.example.com/sub/shared",
                P256dh = P256dh,
                Auth = Auth,
                Platform = "android",
                UpdatedAtUtc = now,
                InvalidatedAtUtc = now,
            });
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Pairing_codes_are_hmac_hashed_and_in_flight_legacy_sha256_sessions_still_claim_cleanly()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(
            connectionString,
            new Dictionary<string, string>
            {
                ["Cloud:PairingCodeHmacKey"] = "unit-test-pairing-hmac-secret-key-2026",
            });
        using var anonymous = factory.CreateClient();

        var createResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = (await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var stored = await db.PairingSessions.AsNoTracking().SingleAsync(s => s.Id == created.SessionId);
            // Stored hash must be HMAC-SHA256, NOT unsalted SHA-256(code).
            Assert.NotEqual(PairingCode.Hash(created.Code), stored.CodeHash);
            Assert.Equal(64, stored.CodeHash.Length);

            // Seed a pre-upgrade legacy SHA-256 pairing session and verify manual claim (SessionId == null) still succeeds.
            var legacyFamilyId = Guid.NewGuid();
            var legacyDesktopId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            db.Families.Add(new Family { Id = legacyFamilyId, CreatedAtUtc = now, TimeZoneId = "Asia/Ho_Chi_Minh" });
            db.Devices.Add(new Device
            {
                Id = legacyDesktopId,
                FamilyId = legacyFamilyId,
                Kind = DeviceKind.Desktop,
                DisplayName = "Legacy PC",
                Platform = "windows",
                CreatedAtUtc = now,
            });
            db.PairingSessions.Add(new PairingSession
            {
                Id = Guid.NewGuid(),
                FamilyId = legacyFamilyId,
                DesktopDeviceId = legacyDesktopId,
                CodeHash = PairingCode.Hash("ABCD2345"),
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(10),
            });
            await db.SaveChangesAsync();
        }

        var legacyClaim = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest("ABCD-2345", "Parent Phone", "android", "1.0.0", SessionId: null, "Asia/Ho_Chi_Minh"));
        Assert.Equal(HttpStatusCode.OK, legacyClaim.StatusCode);
    }

    [Fact]
    public async Task Delivered_command_obeys_redelivery_cooldown_and_family_deletion_prunes_command_wait_buckets()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var clock = new AdvanceableTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        await using var factory = new CloudApiFactory(
            connectionString,
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });

        using var anonymous = factory.CreateClient();
        var session = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"))).Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var claim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android", SessionId: session.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        using var desktop = CreateClient(factory, session.DesktopToken);
        using var mobile = CreateClient(factory, claim!.MobileToken);

        Guid desktopDeviceId;
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            desktopDeviceId = await db.Devices
                .Where(d => d.FamilyId == claim.FamilyId && d.Kind == DeviceKind.Desktop)
                .Select(d => d.Id)
                .SingleAsync();
        }

        var createCmd = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopDeviceId));
        Assert.Equal(HttpStatusCode.Created, createCmd.StatusCode);

        // First poll transitions Pending -> Delivered.
        var firstDelivery = await desktop.GetAsync("/v1/commands/pending?wait=0");
        Assert.Equal(HttpStatusCode.OK, firstDelivery.StatusCode);

        // Immediate second poll within RedeliveryCooldown returns 204 NoContent instead of spinning.
        clock.Advance(TimeSpan.FromSeconds(3));
        var cooldownPoll = await desktop.GetAsync("/v1/commands/pending?wait=0");
        Assert.Equal(HttpStatusCode.NoContent, cooldownPoll.StatusCode);

        // Advancing past RedeliveryCooldown re-delivers the unacknowledged command for at-least-once recovery.
        clock.Advance(CommandEndpoints.RedeliveryCooldown);
        var redelivered = await desktop.GetAsync("/v1/commands/pending?wait=0");
        Assert.Equal(HttpStatusCode.OK, redelivered.StatusCode);

        // Active desktop long-poll bucket is immediately woken and pruned when the family is deleted.
        var waitRegistry = factory.Services.GetRequiredService<CommandWaitRegistry>();
        using var subscription = waitRegistry.Subscribe(desktopDeviceId);
        Assert.Equal(1, waitRegistry.ActiveBucketCount);

        var deleteFamily = await mobile.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new DeleteFamilyRequest("XÓA")),
        });
        Assert.Equal(HttpStatusCode.OK, deleteFamily.StatusCode);
        Assert.Equal(0, waitRegistry.ActiveBucketCount);
    }

    [Fact]
    public async Task Healthz_verifies_migrated_schema_and_websocket_only_push_ignores_stale_webpush_registrations()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        // 1. Empty 0-byte unmigrated SQLite file must return 503 unhealthy on /healthz.
        var emptyDbPath = Path.Combine(Path.GetTempPath(), $"edufocus-unmigrated-{Guid.NewGuid():N}.db");
        try
        {
            var emptyConn = $"Data Source={emptyDbPath};Foreign Keys=True;Pooling=False";
            await using (var unmigratedFactory = new CloudApiFactory(emptyConn))
            {
                using var unmigratedClient = unmigratedFactory.CreateClient();
                var unhealthy = await unmigratedClient.GetAsync("/healthz");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, unhealthy.StatusCode);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                try { File.Delete(emptyDbPath + suffix); } catch { }
            }
        }

        // 2. Migrated DB returns 200 healthy, and when Push:Enabled=false + Push:WebSocketEnabled=true
        //    with the real WebPushSender and a stale PushRegistration row in SQLite, offline WSS
        //    notifications defer cleanly as no_transport with AttemptCount == 0.
        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(
            connectionString,
            new Dictionary<string, string>
            {
                ["Push:Enabled"] = "false",
                ["Push:WebSocketEnabled"] = "true",
            },
            services => services.RemoveAll<IHostedService>());

        using var anonymous = factory.CreateClient();
        var healthy = await anonymous.GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, healthy.StatusCode);

        var session = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", "Asia/Ho_Chi_Minh")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var claim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android", SessionId: session.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        // Pre-seed a stale Web Push registration from a prior config before Push:Enabled was turned off.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = Guid.NewGuid(),
                DeviceId = claim!.DeviceId,
                Endpoint = "https://push.example.com/sub/stale",
                P256dh = P256dh,
                Auth = Auth,
                Platform = "android",
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            });
            var prefs = await db.NotificationPreferences.SingleAsync(p => p.FamilyId == claim.FamilyId);
            prefs.QuietStartMinutes = 0;
            prefs.QuietEndMinutes = 0;
            await db.SaveChangesAsync();
        }

        using var desktop = CreateClient(factory, session.DesktopToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        var syncRes = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest([
                new SyncEventDto(
                    "sec-stale-push",
                    ContractSyncEventType.SecurityAlert,
                    DateTimeOffset.UtcNow,
                    JsonSerializer.SerializeToElement(new { kind = "clock_jump", localDate = today })),
            ]));
        Assert.Equal(HttpStatusCode.OK, syncRes.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<PushDispatchService>();
            await dispatcher.DispatchPendingAsync(CancellationToken.None);
        }

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var notification = await db.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(NotificationStatus.Pending, notification.Status);
            Assert.Equal("no_transport", notification.FailureCode);
            Assert.Equal(0, notification.AttemptCount);
        }
    }

    [Fact]
    public async Task Concurrent_SQLite_WAL_Snapshot_Command_and_Sync_transactions_succeed_without_SQLITE_BUSY_SNAPSHOT_and_RedactingEnricher_masks_Phase8_9_secrets()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString, new Dictionary<string, string>
        {
            ["RateLimiting:CommandCreatePerHour"] = "500",
            ["RateLimiting:RequestsPerMinute"] = "5000",
            ["RateLimiting:SyncRequestsPerMinute"] = "5000",
            ["RateLimiting:PreAuthRequestsPerMinute"] = "5000",
        });
        using var anonymous = factory.CreateClient();

        var session = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", "Asia/Ho_Chi_Minh")))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        var claim = await (await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android", SessionId: session.SessionId.ToString("D"))))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        using var desktop = CreateClient(factory, session.DesktopToken);
        using var mobile = CreateClient(factory, claim!.MobileToken);
        var linkStatus = await desktop.GetFromJsonAsync<LinkStatusResponse>("/v1/link/status", Json);
        var desktopDeviceId = linkStatus!.DeviceId!.Value;

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

        // Fire interleaved concurrent SyncEvents + CreateCommand + Poll + ReportResult + Rotate/Status against file SQLite WAL:
        var syncTasks = Enumerable.Range(0, 12).Select(async i =>
        {
            var res = await desktop.PostAsJsonAsync(
                "/v1/sync/events",
                new SyncBatchRequest([
                    new SyncEventDto(
                        $"wal-stress-{i}",
                        ContractSyncEventType.BlockedAttempt,
                        DateTimeOffset.UtcNow,
                        JsonSerializer.SerializeToElement(new { category = "gaming", count = 1, localDate = today })),
                ]));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        });

        var cmdLoopTask = Task.Run(async () =>
        {
            for (var i = 0; i < 6; i++)
            {
                var createRes = await mobile.PostAsJsonAsync(
                    "/v1/commands",
                    new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopDeviceId, ReplacePending: true));
                Assert.True(
                    createRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
                    $"Unexpected command create status: {createRes.StatusCode}");

                var pollRes = await desktop.GetAsync("/v1/commands/pending?wait=0");
                Assert.True(
                    pollRes.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent,
                    $"Unexpected command poll status: {pollRes.StatusCode}");

                if (pollRes.StatusCode == HttpStatusCode.OK)
                {
                    var cmd = await pollRes.Content.ReadFromJsonAsync<CommandDto>(Json);
                    var repRes = await desktop.PostAsJsonAsync(
                        $"/v1/commands/{cmd!.Id:D}/result",
                        new ReportCommandResultRequest(EduFocus.Cloud.Contracts.Commands.RemoteCommandOutcome.Succeeded, "ok"));
                    Assert.Equal(HttpStatusCode.OK, repRes.StatusCode);
                }
            }
        });

        await Task.WhenAll(syncTasks.Append(cmdLoopTask));

        // Verify RedactingEnricher masks Phase 8/9 billing, school admin, and E2EE properties:
        var enricher = new EduFocus.Cloud.Api.Logging.RedactingEnricher();
        var logProps = new[]
        {
            new Serilog.Events.LogEventProperty("schoolAdminApiKey", new Serilog.Events.ScalarValue("efsa_secret")),
            new Serilog.Events.LogEventProperty("purchaseToken", new Serilog.Events.ScalarValue("gp_tok_secret")),
            new Serilog.Events.LogEventProperty("voucherCode", new Serilog.Events.ScalarValue("EF-SCHOOL-123")),
            new Serilog.Events.LogEventProperty("signedToken", new Serilog.Events.ScalarValue("ed25519_lease")),
            new Serilog.Events.LogEventProperty("ciphertext", new Serilog.Events.ScalarValue("base64_blob")),
            new Serilog.Events.LogEventProperty("safeField", new Serilog.Events.ScalarValue("visible")),
        };
        var logEvent = new Serilog.Events.LogEvent(
            DateTimeOffset.UtcNow,
            Serilog.Events.LogEventLevel.Information,
            exception: null,
            Serilog.Events.MessageTemplate.Empty,
            logProps);
        enricher.Enrich(logEvent, new SimplePropertyFactory());

        Assert.Equal("\"[REDACTED]\"", logEvent.Properties["schoolAdminApiKey"].ToString());
        Assert.Equal("\"[REDACTED]\"", logEvent.Properties["purchaseToken"].ToString());
        Assert.Equal("\"[REDACTED]\"", logEvent.Properties["voucherCode"].ToString());
        Assert.Equal("\"[REDACTED]\"", logEvent.Properties["signedToken"].ToString());
        Assert.Equal("\"[REDACTED]\"", logEvent.Properties["ciphertext"].ToString());
        Assert.Equal("\"visible\"", logEvent.Properties["safeField"].ToString());

        // Verify NormalizeCode preserves snake_case underscores ("stream_unavailable"):
        var normalizeMethod = typeof(PushDispatchService).GetMethod(
            "NormalizeCode",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Assert.Equal("stream_unavailable", (string)normalizeMethod.Invoke(null, ["stream_unavailable"])!);
        Assert.Equal("push_unavailable", (string)normalizeMethod.Invoke(null, ["push-unavailable"])!);
    }

    private sealed class SimplePropertyFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public Serilog.Events.LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) =>
            new(name, new Serilog.Events.ScalarValue(value));
    }

    private static HttpClient CreateClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed class AdvanceableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
