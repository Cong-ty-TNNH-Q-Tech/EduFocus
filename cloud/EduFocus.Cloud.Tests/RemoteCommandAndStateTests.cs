using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Commands;
using EduFocus.Cloud.Api.Jobs;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.Snapshots;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ContractCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;
using ContractCommandOutcome = EduFocus.Cloud.Contracts.Commands.RemoteCommandOutcome;
using ContractCommandStatus = EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus;
using ContractStateSource = EduFocus.Cloud.Contracts.Sync.ProtectionStateSource;
using EntityCommandKind = EduFocus.Cloud.Data.Entities.RemoteCommandKind;
using EntityCommandStatus = EduFocus.Cloud.Data.Entities.RemoteCommandStatus;
using SyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class RemoteCommandAndStateTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Long_poll_delivers_command_within_seconds_and_result_is_idempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        var (desktop, mobile, desktopDeviceId, mobileDeviceId, familyId) = await PairFamilyAsync(factory);
        using var _d = desktop;
        using var _m = mobile;

        // Start desktop long-poll before mobile creates the command.
        var longPollTask = desktop.GetAsync("/v1/commands/pending?wait=10");
        await Task.Delay(100);

        var createResponse = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopDeviceId),
            Json);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.NotNull(created);
        Assert.Equal(desktopDeviceId, created.TargetDeviceId);
        Assert.Equal(mobileDeviceId, created.RequestedByDeviceId);
        Assert.Equal(ContractCommandKind.EnableProtection, created.Kind);

        var pendingResponse = await longPollTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.OK, pendingResponse.StatusCode);
        var delivered = await pendingResponse.Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.NotNull(delivered);
        Assert.Equal(created.Id, delivered.Id);
        Assert.Equal(ContractCommandStatus.Delivered, delivered.Status);
        Assert.NotNull(delivered.DeliveredAtUtc);

        // While the command is Delivered (in-flight on desktop), a new command returns 409 command_pending.
        var conflictResponse = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.DisableProtection, desktopDeviceId),
            Json);
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);
        var conflictBody = await conflictResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("command_pending", conflictBody!.Error.Code);

        // Desktop reports succeeded result.
        var resultResponse = await desktop.PostAsJsonAsync(
            $"/v1/commands/{created.Id}/result",
            new ReportCommandResultRequest(ContractCommandOutcome.Succeeded, "ok"),
            Json);
        Assert.Equal(HttpStatusCode.OK, resultResponse.StatusCode);
        var completed = await resultResponse.Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.Equal(ContractCommandStatus.Succeeded, completed!.Status);
        Assert.Equal("ok", completed.ResultCode);

        // Duplicate/retry result submission does not mutate state or create duplicate audit logs.
        var duplicateResult = await desktop.PostAsJsonAsync(
            $"/v1/commands/{created.Id}/result",
            new ReportCommandResultRequest(ContractCommandOutcome.Failed, "protection_engine_error"),
            Json);
        Assert.Equal(HttpStatusCode.OK, duplicateResult.StatusCode);
        var afterDuplicate = await duplicateResult.Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.Equal(ContractCommandStatus.Succeeded, afterDuplicate!.Status);
        Assert.Equal("ok", afterDuplicate.ResultCode);

        // Mobile reads final command status.
        var mobileRead = await mobile.GetFromJsonAsync<CommandDto>($"/v1/commands/{created.Id}", Json);
        Assert.Equal(ContractCommandStatus.Succeeded, mobileRead!.Status);
        Assert.Equal("ok", mobileRead.ResultCode);

        await using var db = TestDatabase.CreateContext(connectionString);
        var audits = await db.CloudAuditLogs
            .AsNoTracking()
            .Where(a => a.FamilyId == familyId)
            .Select(a => a.Action)
            .ToListAsync();
        Assert.Single(audits, a => a == "CommandCreated");
        Assert.Single(audits, a => a == "CommandDelivered");
        Assert.Single(audits, a => a == "CommandCompleted");
    }

    [Fact]
    public async Task New_command_supersedes_pending_command_and_expired_commands_are_not_delivered()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var clock = new AdvanceableTimeProvider(DateTimeOffset.Parse("2026-12-10T10:00:00Z"));
        await using var factory = new CloudApiFactory(
            connectionString,
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        var (desktop, mobile, desktopDeviceId, _, _) = await PairFamilyAsync(factory);
        using var _d = desktop;
        using var _m = mobile;

        // First command stays Pending (desktop offline).
        var firstRes = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopDeviceId),
            Json);
        Assert.Equal(HttpStatusCode.Created, firstRes.StatusCode);
        var first = (await firstRes.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        // Explicit ReplacePending = false returns 409 command_pending.
        var noReplaceRes = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                ContractCommandKind.DisableProtection,
                desktopDeviceId,
                ReplacePending: false),
            Json);
        Assert.Equal(HttpStatusCode.Conflict, noReplaceRes.StatusCode);
        Assert.Equal(
            "command_pending",
            (await noReplaceRes.Content.ReadFromJsonAsync<ApiErrorResponse>(Json))!.Error.Code);

        // Default ReplacePending = true cancels the old Pending command and creates the new one.
        var secondRes = await mobile.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.DisableProtection, desktopDeviceId),
            Json);
        Assert.Equal(HttpStatusCode.Created, secondRes.StatusCode);
        var second = (await secondRes.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        var firstStatus = await mobile.GetFromJsonAsync<CommandDto>($"/v1/commands/{first.Id}", Json);
        Assert.Equal(ContractCommandStatus.Cancelled, firstStatus!.Status);
        Assert.Equal("superseded", firstStatus.ResultCode);

        // Advance past the 5-minute TTL before desktop polls.
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        var expiredPoll = await desktop.GetAsync("/v1/commands/pending?wait=0");
        Assert.Equal(HttpStatusCode.NoContent, expiredPoll.StatusCode);

        var secondStatus = await mobile.GetFromJsonAsync<CommandDto>($"/v1/commands/{second.Id}", Json);
        Assert.Equal(ContractCommandStatus.Expired, secondStatus!.Status);
        Assert.Equal("expired", secondStatus.ResultCode);
    }

    [Fact]
    public async Task Protection_state_sync_upserts_latest_wins_and_protection_off_accepts_remote()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        var (desktop, mobile, desktopDeviceId, _, familyId) = await PairFamilyAsync(factory);
        using var _d = desktop;
        using var _m = mobile;

        // Before first sync, protection/state returns HasState = false with desktop metadata.
        var initial = await mobile.GetFromJsonAsync<ProtectionStateDto>("/v1/protection/state", Json);
        Assert.NotNull(initial);
        Assert.Equal(desktopDeviceId, initial.DeviceId);
        Assert.False(initial.HasState);
        Assert.Null(initial.Enabled);
        Assert.NotNull(initial.LastSeenAtUtc);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var t1 = now.AddMinutes(-2);
        var t0 = now.AddMinutes(-10);
        var t2 = now.AddMinutes(-1);
        var overrideUntil = now.AddHours(1);

        // 1. Sync initial state (ON, manual at t1).
        await PostSyncAsync(desktop, new SyncEventDto(
            "state-1",
            SyncEventType.ProtectionState,
            now,
            JsonSerializer.SerializeToElement(new
            {
                enabled = true,
                source = "manual",
                changedAtUtc = t1,
                localDate = today.ToString("yyyy-MM-dd"),
            })));

        var stateAfterT1 = await mobile.GetFromJsonAsync<ProtectionStateDto>("/v1/protection/state", Json);
        Assert.True(stateAfterT1!.HasState);
        Assert.True(stateAfterT1.Enabled);
        Assert.Equal(ContractStateSource.Manual, stateAfterT1.Source);
        Assert.Equal(t1, stateAfterT1.LastChangedAtUtc);

        // 2. Out-of-order older event (t0 < t1) is ignored by latest-wins upsert.
        await PostSyncAsync(desktop, new SyncEventDto(
            "state-0-stale",
            SyncEventType.ProtectionState,
            now,
            JsonSerializer.SerializeToElement(new
            {
                enabled = false,
                source = "none",
                changedAtUtc = t0,
                localDate = today.ToString("yyyy-MM-dd"),
            })));

        var stateAfterStale = await mobile.GetFromJsonAsync<ProtectionStateDto>("/v1/protection/state", Json);
        Assert.True(stateAfterStale!.Enabled);
        Assert.Equal(ContractStateSource.Manual, stateAfterStale.Source);
        Assert.Equal(t1, stateAfterStale.LastChangedAtUtc);

        // 3. Newer remote disable state (t2 > t1) + protection_off(source=remote).
        await PostSyncAsync(
            desktop,
            new SyncEventDto(
                "state-2-remote-off",
                SyncEventType.ProtectionState,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    enabled = false,
                    source = "remote",
                    scheduleOverrideUntilUtc = overrideUntil,
                    changedAtUtc = t2,
                    localDate = today.ToString("yyyy-MM-dd"),
                })),
            new SyncEventDto(
                "prot-off-remote-1",
                SyncEventType.ProtectionOff,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    source = "remote",
                    localDate = today.ToString("yyyy-MM-dd"),
                })));

        var finalState = await mobile.GetFromJsonAsync<ProtectionStateDto>("/v1/protection/state", Json);
        Assert.False(finalState!.Enabled);
        Assert.Equal(ContractStateSource.Remote, finalState.Source);
        Assert.Equal(overrideUntil, finalState.ScheduleOverrideUntilUtc);
        Assert.Equal(t2, finalState.LastChangedAtUtc);

        await using var db = TestDatabase.CreateContext(connectionString);
        var notification = await db.Notifications
            .AsNoTracking()
            .SingleAsync(n => n.FamilyId == familyId);
        Assert.Equal(NotificationCategory.ProtectionOff, notification.Category);
        Assert.Equal("protection_off:remote:prot-off-remote-1", notification.DedupeKey);
    }

    [Fact]
    public async Task Cross_family_isolation_role_checks_and_rate_limits_are_enforced()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString, new Dictionary<string, string>
        {
            ["RateLimiting:CommandCreatePerHour"] = "2",
        });

        var (desktopA, mobileA, desktopIdA, _, _) = await PairFamilyAsync(factory);
        var (desktopB, mobileB, desktopIdB, _, _) = await PairFamilyAsync(factory);
        using var _da = desktopA;
        using var _ma = mobileA;
        using var _db = desktopB;
        using var _mb = mobileB;

        // Role enforcement: desktop cannot create commands or read mobile endpoints; mobile cannot poll/report.
        var desktopCreate = await desktopA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopIdA),
            Json);
        Assert.Equal(HttpStatusCode.Forbidden, desktopCreate.StatusCode);

        var desktopState = await desktopA.GetAsync("/v1/protection/state");
        Assert.Equal(HttpStatusCode.Forbidden, desktopState.StatusCode);

        var mobilePoll = await mobileA.GetAsync("/v1/commands/pending");
        Assert.Equal(HttpStatusCode.Forbidden, mobilePoll.StatusCode);

        // Family A creates a valid command.
        var cmdARes = await mobileA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopIdA),
            Json);
        Assert.Equal(HttpStatusCode.Created, cmdARes.StatusCode);
        var cmdA = (await cmdARes.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        // Cross-family isolation: Family B receives 404 NotFound for all Family A resources.
        var crossCreate = await mobileB.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.DisableProtection, desktopIdA),
            Json);
        Assert.Equal(HttpStatusCode.NotFound, crossCreate.StatusCode);

        var crossGetCmd = await mobileB.GetAsync($"/v1/commands/{cmdA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossGetCmd.StatusCode);

        var crossGetState = await mobileB.GetAsync($"/v1/protection/state?deviceId={desktopIdA}");
        Assert.Equal(HttpStatusCode.NotFound, crossGetState.StatusCode);

        var crossReportResult = await desktopB.PostAsJsonAsync(
            $"/v1/commands/{cmdA.Id}/result",
            new ReportCommandResultRequest(ContractCommandOutcome.Succeeded, "ok"),
            Json);
        Assert.Equal(HttpStatusCode.NotFound, crossReportResult.StatusCode);

        // Token without 'control' scope receives 403 Forbidden on control endpoints.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var tokenWithoutControl = "efm_" + new string('A', 43);
            var hash = Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.ASCII.GetBytes(tokenWithoutControl)));
            var mobileDeviceA = await db.Devices
                .AsNoTracking()
                .FirstAsync(d => d.Kind == DeviceKind.Mobile && d.FamilyId != Guid.Empty);
            db.DeviceTokens.Add(new DeviceToken
            {
                Id = Guid.NewGuid(),
                DeviceId = mobileDeviceA.Id,
                TokenHash = hash,
                Scopes = "read,prefs,family:admin",
                CreatedAtUtc = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();

            using var noControlClient = factory.CreateClient();
            noControlClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokenWithoutControl);
            var forbiddenNoScope = await noControlClient.PostAsJsonAsync(
                "/v1/commands",
                new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopIdA),
                Json);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenNoScope.StatusCode);
        }

        // Hourly rate limit per mobile device: Family B already used 1 permit above; 2nd succeeds, 3rd returns 429.
        var allowedB = await mobileB.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopIdB),
            Json);
        Assert.Equal(HttpStatusCode.Created, allowedB.StatusCode);

        var rateLimitedB = await mobileB.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.DisableProtection, desktopIdB),
            Json);
        Assert.Equal(HttpStatusCode.TooManyRequests, rateLimitedB.StatusCode);
        Assert.NotNull(rateLimitedB.Headers.RetryAfter);
        var rlBody = await rateLimitedB.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("rate_limited", rlBody!.Error.Code);
    }

    [Fact]
    public async Task Migration_backfills_control_scope_rollback_removes_it_and_retention_cleans_30_day_commands()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        // 1. Migrate up to AddSessionActivityReports (before AddRemoteCommandsAndProtectionState),
        // seed an active token without 'control' and a revoked token without 'control', then migrate to latest.
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            await db.Database.EnsureDeletedAsync();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261207122300_AddSessionActivityReports");
        }

        var now = DateTimeOffset.Parse("2026-12-10T12:00:00Z");
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();
        var mobileId = Guid.NewGuid();
        var activeTokenId = Guid.NewGuid();
        var revokedTokenId = Guid.NewGuid();

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.Families.Add(new Family
            {
                Id = familyId,
                CreatedAtUtc = now,
                TimeZoneId = "Asia/Ho_Chi_Minh",
            });
            db.Devices.AddRange(
                new Device
                {
                    Id = desktopId,
                    FamilyId = familyId,
                    Kind = DeviceKind.Desktop,
                    DisplayName = "PC",
                    Platform = "windows",
                    CreatedAtUtc = now,
                },
                new Device
                {
                    Id = mobileId,
                    FamilyId = familyId,
                    Kind = DeviceKind.Mobile,
                    DisplayName = "Phone",
                    Platform = "android",
                    CreatedAtUtc = now,
                });
            db.DeviceTokens.AddRange(
                new DeviceToken
                {
                    Id = activeTokenId,
                    DeviceId = mobileId,
                    TokenHash = new string('1', 64),
                    Scopes = "read,prefs,family:admin",
                    CreatedAtUtc = now,
                },
                new DeviceToken
                {
                    Id = revokedTokenId,
                    DeviceId = desktopId,
                    TokenHash = new string('2', 64),
                    Scopes = "sync,family:admin",
                    CreatedAtUtc = now,
                    RevokedAtUtc = now,
                });
            await db.SaveChangesAsync();

            // Upgrade to latest migration -> active token gets ',control', revoked token untouched.
            await db.Database.MigrateAsync();

            var activeAfterUp = await db.DeviceTokens.AsNoTracking().SingleAsync(t => t.Id == activeTokenId);
            var revokedAfterUp = await db.DeviceTokens.AsNoTracking().SingleAsync(t => t.Id == revokedTokenId);
            Assert.Equal("read,prefs,family:admin,control", activeAfterUp.Scopes);
            Assert.Equal("sync,family:admin", revokedAfterUp.Scopes);

            // Rollback and re-apply migration to verify Down() + Up() idempotency.
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261207122300_AddSessionActivityReports");
            var activeAfterDown = await db.DeviceTokens.AsNoTracking().SingleAsync(t => t.Id == activeTokenId);
            Assert.Equal("read,prefs,family:admin", activeAfterDown.Scopes);

            await db.Database.MigrateAsync();
            var activeAfterReUp = await db.DeviceTokens.AsNoTracking().SingleAsync(t => t.Id == activeTokenId);
            Assert.Equal("read,prefs,family:admin,control", activeAfterReUp.Scopes);
        }

        // 2. Test partial unique index UX_Commands_DesktopDeviceId_Active + 30-day retention & overdue expiry.
        var oldCommandId = Guid.NewGuid();
        var overdueCommandId = Guid.NewGuid();
        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            db.Commands.AddRange(
                new RemoteCommand
                {
                    Id = oldCommandId,
                    FamilyId = familyId,
                    DesktopDeviceId = desktopId,
                    RequestedByDeviceId = mobileId,
                    Kind = EntityCommandKind.EnableProtection,
                    Status = EntityCommandStatus.Succeeded,
                    CreatedAtUtc = now.AddDays(-31),
                    CompletedAtUtc = now.AddDays(-31),
                    ExpiresAtUtc = now.AddDays(-31).AddMinutes(5),
                    ResultCode = "ok",
                },
                new RemoteCommand
                {
                    Id = overdueCommandId,
                    FamilyId = familyId,
                    DesktopDeviceId = desktopId,
                    RequestedByDeviceId = mobileId,
                    Kind = EntityCommandKind.DisableProtection,
                    Status = EntityCommandStatus.Pending,
                    CreatedAtUtc = now.AddMinutes(-10),
                    ExpiresAtUtc = now.AddMinutes(-5),
                });
            await db.SaveChangesAsync();
        }

        // Inserting a second active command for the same desktop violates UX_Commands_DesktopDeviceId_Active.
        await using (var duplicateDb = TestDatabase.CreateContext(connectionString))
        {
            duplicateDb.Commands.Add(new RemoteCommand
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                DesktopDeviceId = desktopId,
                RequestedByDeviceId = mobileId,
                Kind = EntityCommandKind.EnableProtection,
                Status = EntityCommandStatus.Delivered,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(5),
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicateDb.SaveChangesAsync());
        }

        await using (var maintenanceDb = TestDatabase.CreateContext(connectionString))
        {
            var maintenance = new CloudMaintenanceService(
                maintenanceDb,
                Options.Create(new JobOptions()),
                new PushDispatchSignal(),
                new AdvanceableTimeProvider(now),
                NullLogger<CloudMaintenanceService>.Instance);

            var result = await maintenance.RunAsync(CancellationToken.None);
            Assert.Equal(1, result.Deleted.Commands);

            Assert.False(await maintenanceDb.Commands.AnyAsync(c => c.Id == oldCommandId));
            var expired = await maintenanceDb.Commands.AsNoTracking().SingleAsync(c => c.Id == overdueCommandId);
            Assert.Equal(EntityCommandStatus.Expired, expired.Status);
            Assert.Equal("expired", expired.ResultCode);
        }
    }

    [Fact]
    public async Task CommandWaitRegistry_pre_subscription_prevents_lost_wakeup_and_prunes_empty_buckets()
    {
        var registry = new CommandWaitRegistry();
        var deviceA = Guid.NewGuid();
        var deviceB = Guid.NewGuid();

        // Simulate Notify firing right between TryDeliverNextAsync() returning null and WaitAsync() starting.
        using (var subscription = registry.Subscribe(deviceA))
        {
            Assert.Equal(1, registry.ActiveBucketCount);
            registry.Notify(deviceA);

            var signaled = await subscription.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.True(signaled);
        }

        // Disposing the last waiter prunes the device bucket so _buckets never grows unboundedly.
        Assert.Equal(0, registry.ActiveBucketCount);

        // Revoking/removing a device wakes active waiters with false and deletes its bucket.
        using (var revokedSub = registry.Subscribe(deviceB))
        {
            Assert.Equal(1, registry.ActiveBucketCount);
            var waitTask = revokedSub.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
            registry.RemoveDevice(deviceB);

            Assert.False(await waitTask);
            Assert.Equal(0, registry.ActiveBucketCount);
        }
    }

    [Fact]
    public async Task Dual_channel_commands_revoked_requester_cancellation_and_failed_snapshot_cleanup_work_end_to_end()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var clock = new AdvanceableTimeProvider(DateTimeOffset.Parse("2026-12-12T10:00:00Z"));
        await using var factory = new CloudApiFactory(
            connectionString,
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });

        var (desktop, mobileA, desktopDeviceId, _, familyId) = await PairFamilyAsync(factory);
        using var _d = desktop;
        using var _ma = mobileA;

        // 1. SnapshotRateLimiter.ReleaseReservation rolls back reserved cooldown & trial quota cleanly
        var limiter = new SnapshotRateLimiter();
        var t0 = clock.GetUtcNow();
        Assert.Null(limiter.TryAcquireOrReject(new DefaultHttpContext(), familyId, SubscriptionPlanCodes.TrialFamily, t0));
        limiter.ReleaseReservation(familyId, t0);
        Assert.Null(limiter.TryAcquireOrReject(new DefaultHttpContext(), familyId, SubscriptionPlanCodes.TrialFamily, t0.AddSeconds(1)));

        // 2. Dual-channel coexistence: Pending EnableProtection + Pending CaptureSnapshot coexist without cancelling each other!
        var protCreate = await mobileA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(ContractCommandKind.EnableProtection, desktopDeviceId),
            Json);
        Assert.Equal(HttpStatusCode.Created, protCreate.StatusCode);
        var protCmd = (await protCreate.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        var snapCreate = await mobileA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                ContractCommandKind.CaptureSnapshot,
                desktopDeviceId,
                ReplacePending: true,
                SnapshotMode: SnapshotCaptureMode.Both),
            Json);
        Assert.Equal(HttpStatusCode.Created, snapCreate.StatusCode);
        var snapCmd = (await snapCreate.Content.ReadFromJsonAsync<CommandDto>(Json))!;

        var protStillPending = await mobileA.GetFromJsonAsync<CommandDto>($"/v1/commands/{protCmd.Id}", Json);
        Assert.Equal(ContractCommandStatus.Pending, protStillPending!.Status);

        // Windows Service (?kind=protection) receives EnableProtection; WPF (?kind=snapshot) receives CaptureSnapshot independently
        var deliveredProt = await (await desktop.GetAsync("/v1/commands/pending?kind=protection"))
            .Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.Equal(protCmd.Id, deliveredProt!.Id);

        var deliveredSnap = await (await desktop.GetAsync("/v1/commands/pending?kind=snapshot"))
            .Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.Equal(snapCmd.Id, deliveredSnap!.Id);

        // 3. If Desktop uploads a ciphertext blob and then reports Failed, the EncryptedSnapshot blob is purged immediately,
        // and TryExpireCommandAtomicallyAsync never overwrites a terminal command!
        var validEnvelope = new byte[SnapshotEnvelopeCrypto.MinEnvelopeBytes + 16];
        validEnvelope[0] = SnapshotEnvelopeCrypto.CurrentEnvelopeVersion;
        using (var payloadContent = new ByteArrayContent(validEnvelope))
        {
            payloadContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var uploadResp = await desktop.PutAsync($"/v1/snapshots/{snapCmd.Id}/blob", payloadContent);
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
        }

        var failReport = await desktop.PostAsJsonAsync(
            $"/v1/commands/{snapCmd.Id}/result",
            new ReportCommandResultRequest(ContractCommandOutcome.Failed, "camera_unavailable"),
            Json);
        Assert.Equal(HttpStatusCode.OK, failReport.StatusCode);

        await using (var verifyDb = TestDatabase.CreateContext(connectionString))
        {
            Assert.False(await verifyDb.EncryptedSnapshots.AnyAsync(s => s.CommandId == snapCmd.Id));

            var succeedProt = await desktop.PostAsJsonAsync(
                $"/v1/commands/{protCmd.Id}/result",
                new ReportCommandResultRequest(ContractCommandOutcome.Succeeded, "ok"),
                Json);
            Assert.Equal(HttpStatusCode.OK, succeedProt.StatusCode);

            clock.Advance(TimeSpan.FromMinutes(10));
            var staleTracked = new RemoteCommand
            {
                Id = protCmd.Id,
                FamilyId = familyId,
                DesktopDeviceId = desktopDeviceId,
                Kind = EntityCommandKind.EnableProtection,
                Status = EntityCommandStatus.Delivered,
                ExpiresAtUtc = clock.GetUtcNow().AddMinutes(-5),
            };
            Assert.False(await CommandEndpoints.TryExpireCommandAtomicallyAsync(
                verifyDb,
                staleTracked,
                clock.GetUtcNow(),
                CancellationToken.None));
            var persistedProt = await verifyDb.Commands.AsNoTracking().SingleAsync(c => c.Id == protCmd.Id);
            Assert.Equal(EntityCommandStatus.Succeeded, persistedProt.Status);
        }

        // 4. Revoking a secondary parent phone cancels commands requested by that phone and blocks snapshot upload
        Guid phoneBId;
        string phoneBToken;
        await using (var seedDb = TestDatabase.CreateContext(connectionString))
        {
            phoneBId = Guid.NewGuid();
            var (rawToken, tokenHash) = DeviceTokenService.Create(DeviceKind.Mobile);
            phoneBToken = rawToken;
            var now = clock.GetUtcNow();
            seedDb.Devices.Add(new Device
            {
                Id = phoneBId,
                FamilyId = familyId,
                Kind = DeviceKind.Mobile,
                DisplayName = "Secondary Phone",
                Platform = "android",
                AppVersion = "2.6.3",
                CreatedAtUtc = now,
                LastSeenAtUtc = now,
            });
            seedDb.DeviceTokens.Add(new DeviceToken
            {
                Id = Guid.NewGuid(),
                DeviceId = phoneBId,
                TokenHash = tokenHash,
                Scopes = "read,prefs,family:admin,control",
                CreatedAtUtc = now,
            });
            await seedDb.SaveChangesAsync();
        }

        using var mobileB = factory.CreateClient();
        mobileB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", phoneBToken);

        var phoneBSnap = (await (await mobileB.PostAsJsonAsync(
                "/v1/commands",
                new CreateCommandRequest(ContractCommandKind.CaptureSnapshot, desktopDeviceId, SnapshotMode: SnapshotCaptureMode.Screen),
                Json))
            .Content.ReadFromJsonAsync<CommandDto>(Json))!;
        var phoneBDisable = (await (await mobileB.PostAsJsonAsync(
                "/v1/commands",
                new CreateCommandRequest(ContractCommandKind.DisableProtection, desktopDeviceId),
                Json))
            .Content.ReadFromJsonAsync<CommandDto>(Json))!;

        // Deliver phoneBSnap to desktop BEFORE Phone A revokes Phone B
        var deliveredPhoneBSnap = await (await desktop.GetAsync("/v1/commands/pending?kind=snapshot"))
            .Content.ReadFromJsonAsync<CommandDto>(Json);
        Assert.Equal(phoneBSnap.Id, deliveredPhoneBSnap!.Id);

        var revokeResp = await mobileA.DeleteAsync($"/v1/devices/{phoneBId}");
        Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);

        // Both Phone B's Pending DisableProtection AND Delivered CaptureSnapshot are immediately Cancelled!
        var snapAfterRevoke = await mobileA.GetFromJsonAsync<CommandDto>($"/v1/commands/{phoneBSnap.Id}", Json);
        var disableAfterRevoke = await mobileA.GetFromJsonAsync<CommandDto>($"/v1/commands/{phoneBDisable.Id}", Json);
        Assert.Equal(ContractCommandStatus.Cancelled, snapAfterRevoke!.Status);
        Assert.Equal("device_revoked", snapAfterRevoke.ResultCode);
        Assert.Equal(ContractCommandStatus.Cancelled, disableAfterRevoke!.Status);
        Assert.Equal("device_revoked", disableAfterRevoke.ResultCode);

        // Desktop attempting to upload ciphertext for the revoked requester's command is rejected with 409!
        using var latePayload = new ByteArrayContent(validEnvelope);
        latePayload.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var lateUpload = await desktop.PutAsync($"/v1/snapshots/{phoneBSnap.Id}/blob", latePayload);
        Assert.Equal(HttpStatusCode.Conflict, lateUpload.StatusCode);
    }

    private static async Task<(
        HttpClient Desktop,
        HttpClient Mobile,
        Guid DesktopDeviceId,
        Guid MobileDeviceId,
        Guid FamilyId)> PairFamilyAsync(CloudApiFactory factory)
    {
        using var anonymous = factory.CreateClient();
        var sessionRes = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.6.3", "Asia/Ho_Chi_Minh"),
            Json);
        sessionRes.EnsureSuccessStatusCode();
        var session = (await sessionRes.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

        var claimRes = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(
                session.Code,
                "Parent Phone",
                "android",
                "2.6.3",
                session.SessionId.ToString("D"),
                "Asia/Ho_Chi_Minh"),
            Json);
        claimRes.EnsureSuccessStatusCode();
        var claim = (await claimRes.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json))!;

        var desktop = factory.CreateClient();
        desktop.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.DesktopToken);

        var mobile = factory.CreateClient();
        mobile.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", claim.MobileToken);

        var linkStatus = (await desktop.GetFromJsonAsync<LinkStatusResponse>("/v1/link/status", Json))!;
        return (desktop, mobile, linkStatus.DeviceId!.Value, claim.DeviceId, claim.FamilyId);
    }

    private static async Task PostSyncAsync(HttpClient desktop, params SyncEventDto[] events)
    {
        var response = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest(events),
            Json);
        response.EnsureSuccessStatusCode();
        var batch = (await response.Content.ReadFromJsonAsync<SyncBatchResponse>(Json))!;
        Assert.All(batch.Results, r => Assert.Equal(SyncEventResultStatus.Applied, r.Status));
    }

    private sealed class AdvanceableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}
