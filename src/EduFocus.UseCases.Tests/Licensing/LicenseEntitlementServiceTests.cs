using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.UseCases.Licensing;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Licensing;

public sealed class LicenseEntitlementServiceTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RefreshFromCloud_persists_valid_lease_and_survives_7d_offline_plus_72h_grace_period()
    {
        var harness = new Harness(BaseNow);
        await harness.SeedLinkedCloudAsync();

        var issuedAt = BaseNow;
        var subExpires = BaseNow.AddDays(300);
        var leaseExpires = BaseNow.AddDays(7);
        var graceExpires = leaseExpires.AddHours(72);

        harness.Sync.RemoteLicenseLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2b_school_standard",
            "Trường THPT Chuyên Thái Nguyên",
            [
                DesktopEntitlementCodes.MobileAppAccess,
                DesktopEntitlementCodes.AdvancedAttentionAi,
                DesktopEntitlementCodes.LiveSnapshot,
                DesktopEntitlementCodes.ExtendedReports
            ],
            issuedAt,
            subExpires,
            leaseExpires,
            graceExpires);

        var refreshed = await harness.Service.RefreshFromCloudAsync();

        refreshed.State.Should().Be(LocalLicenseState.Active);
        refreshed.IsProActive.Should().BeTrue();
        refreshed.IsInstitutional.Should().BeTrue();
        refreshed.SchoolOrganizationName.Should().Be("Trường THPT Chuyên Thái Nguyên");
        refreshed.HasEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeTrue();
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeTrue();
        harness.Audits.Entries.Should().ContainSingle(x => x.EventType == AuditEventType.LicenseRefreshed);

        // Simulate 5 days completely offline -> still Active
        harness.Sync.LicenseFailure = new CloudSyncException(CloudErrorCodes.Network, "Offline", isNetworkError: true);
        harness.AdvanceTime(TimeSpan.FromDays(5));

        var day5 = await harness.Service.GetCurrentStatusAsync();
        day5.State.Should().Be(LocalLicenseState.Active);
        (await harness.Service.HasEntitlementAsync(DesktopEntitlementCodes.AdvancedAttentionAi)).Should().BeTrue();

        // Advance past 7-day lease into the 72-hour grace window (Day 8.5) -> GracePeriod, still keeps Pro entitlements
        harness.AdvanceTime(TimeSpan.FromDays(3.5));
        var day8Half = await harness.Service.GetCurrentStatusAsync();
        day8Half.State.Should().Be(LocalLicenseState.GracePeriod);
        day8Half.IsProActive.Should().BeTrue();
        (await harness.Service.HasEntitlementAsync(DesktopEntitlementCodes.AdvancedAttentionAi)).Should().BeTrue();
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeTrue();

        // Advance past 7d + 72h grace (Day 11) -> expires cleanly without tamper audit
        harness.AdvanceTime(TimeSpan.FromDays(2.5));
        var day11 = await harness.Service.GetCurrentStatusAsync();
        day11.State.Should().Be(LocalLicenseState.UnlicensedExpired);
        day11.IsProActive.Should().BeFalse();
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeFalse();
        harness.Audits.Entries.Should().NotContain(x => x.EventType == AuditEventType.LicenseTamperDetected);
    }

    [Fact]
    public async Task Tampering_sqlite_columns_or_replaying_other_device_token_is_rejected_and_audited()
    {
        var harness = new Harness(BaseNow);
        await harness.SeedLinkedCloudAsync();

        harness.Sync.RemoteLicenseLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "expired_unlicensed",
            null,
            [],
            BaseNow,
            BaseNow,
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));

        await harness.Service.RefreshFromCloudAsync();
        var stored = (await harness.Leases.GetAsync())!;

        // Attacker edits SQLite columns (PlanCode + EntitlementsCsv + GraceExpiresAtUtc) while keeping old SignedToken
        var tamperedRow = LicenseLease.Create(
            stored.FamilyId,
            stored.DesktopDeviceId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi, DesktopEntitlementCodes.LiveSnapshot],
            stored.SignedToken,
            stored.IssuedAtUtc,
            BaseNow.AddYears(5).UtcDateTime,
            BaseNow.AddYears(5).UtcDateTime,
            BaseNow.AddYears(5).UtcDateTime,
            stored.VerifiedMonotonicTicks,
            stored.VerifiedWallClockUtc,
            stored.UpdatedAtUtc,
            stored.Id);

        await harness.Leases.UpsertAsync(tamperedRow);
        harness.Service.InvalidateCache();

        var afterColumnTamper = await harness.Service.GetCurrentStatusAsync();
        afterColumnTamper.State.Should().Be(LocalLicenseState.TamperedOrInvalid);
        afterColumnTamper.IsProActive.Should().BeFalse();
        afterColumnTamper.WarningCode.Should().Be("db_column_mismatch");
        (await harness.Service.HasEntitlementAsync(DesktopEntitlementCodes.AdvancedAttentionAi)).Should().BeFalse();

        // Repeated reads do not spam duplicate audit rows for the same tamper state
        _ = await harness.Service.GetCurrentStatusAsync();
        harness.Audits.Entries.Count(x => x.EventType == AuditEventType.LicenseTamperDetected).Should().Be(1);

        // Attacker replaces row with a genuinely signed Pro token belonging to ANOTHER desktop device
        var otherDesktopId = Guid.NewGuid();
        var otherDeviceLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            otherDesktopId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi],
            BaseNow,
            BaseNow.AddDays(365),
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));

        await harness.Leases.UpsertAsync(LicenseLease.Create(
            FakeCloudSyncPort.FamilyId,
            otherDesktopId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi],
            otherDeviceLease.SignedToken,
            BaseNow.UtcDateTime,
            BaseNow.AddDays(365).UtcDateTime,
            BaseNow.AddDays(7).UtcDateTime,
            BaseNow.AddDays(10).UtcDateTime,
            0,
            BaseNow.UtcDateTime,
            BaseNow.UtcDateTime));
        harness.Service.InvalidateCache();

        var afterReplay = await harness.Service.GetCurrentStatusAsync();
        afterReplay.State.Should().Be(LocalLicenseState.TamperedOrInvalid);
        afterReplay.IsProActive.Should().BeFalse();
        harness.Audits.Entries.Count(x => x.EventType == AuditEventType.LicenseTamperDetected).Should().Be(2);
    }

    [Fact]
    public async Task Rolling_back_wall_clock_relative_to_monotonic_clock_or_reboot_high_water_mark_is_rejected()
    {
        var harness = new Harness(BaseNow);
        await harness.SeedLinkedCloudAsync();

        harness.Sync.RemoteLicenseLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2c_family_monthly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi],
            BaseNow,
            BaseNow.AddDays(30),
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));

        var initial = await harness.Service.RefreshFromCloudAsync();
        initial.IsProActive.Should().BeTrue();

        // Real hardware monotonic clock advances 4 hours, while attacker sets OS wall clock BACK by 2 days
        harness.Monotonic.Ticks += TimeSpan.FromHours(4);
        harness.Time.Advance(TimeSpan.FromDays(-2));

        // Both synchronous cached check and async check immediately reject Pro entitlements
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeFalse();

        var rolledBack = await harness.Service.GetCurrentStatusAsync();
        rolledBack.State.Should().Be(LocalLicenseState.TamperedOrInvalid);
        rolledBack.WarningCode.Should().Be("clock_rollback");
        harness.Audits.Entries.Should().Contain(x => x.EventType == AuditEventType.LicenseTamperDetected);
    }

    [Fact]
    public async Task RefreshFromCloud_heals_ntp_clock_step_back_and_slow_local_clock_without_false_tamper_audit()
    {
        // Part A: PC clock initially ran +20 minutes fast, advancing VerifiedWallClockUtc, then Windows NTP stepped it back.
        var fastStart = BaseNow.AddMinutes(20);
        var harness = new Harness(fastStart);
        await harness.SeedLinkedCloudAsync();

        var trueUtc = BaseNow.AddMinutes(2);
        harness.Sync.RemoteLicenseLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi, DesktopEntitlementCodes.LiveSnapshot],
            BaseNow,
            BaseNow.AddDays(365),
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));

        (await harness.Service.RefreshFromCloudAsync()).IsProActive.Should().BeTrue();

        // Windows NTP corrects local wall clock back by -18 minutes to true UTC:
        harness.Time.Advance(TimeSpan.FromMinutes(-18));
        (await harness.Service.GetCurrentStatusAsync()).WarningCode.Should().Be("clock_rollback");
        var tamperCountBeforeOnlineRefresh = harness.Audits.Entries.Count(x => x.EventType == AuditEventType.LicenseTamperDetected);

        // Online RefreshFromCloudAsync fetches fresh lease stamped at trueUtc and heals the poisoned high-water mark!
        harness.Sync.RemoteLicenseLease = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi, DesktopEntitlementCodes.LiveSnapshot],
            trueUtc,
            trueUtc.AddDays(365),
            trueUtc.AddDays(7),
            trueUtc.AddDays(10));

        var recovered = await harness.Service.RefreshFromCloudAsync();
        recovered.State.Should().Be(LocalLicenseState.Active);
        recovered.IsProActive.Should().BeTrue();
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.LiveSnapshot).Should().BeTrue();
        (await harness.Service.GetCurrentStatusAsync()).IsProActive.Should().BeTrue();
        harness.Audits.Entries.Count(x => x.EventType == AuditEventType.LicenseTamperDetected)
            .Should().Be(tamperCountBeforeOnlineRefresh);

        // Part B: PC clock is 15 minutes SLOW relative to Cloud UTC across both live session and offline reboot.
        var slowHarness = new Harness(BaseNow.AddMinutes(-15));
        await slowHarness.SeedLinkedCloudAsync();
        slowHarness.Sync.RemoteLicenseLease = slowHarness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2c_family_monthly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi],
            BaseNow,
            BaseNow.AddDays(30),
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));

        var slowRefreshed = await slowHarness.Service.RefreshFromCloudAsync();
        slowRefreshed.State.Should().Be(LocalLicenseState.Active);
        slowHarness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeTrue();
        slowHarness.Audits.Entries.Should().NotContain(x => x.EventType == AuditEventType.LicenseTamperDetected);

        // Simulate reboot (clearing in-memory _sessionAnchor) while PC clock is still slow (+1 min elapsed):
        slowHarness.AdvanceTime(TimeSpan.FromMinutes(1));
        slowHarness.Service.InvalidateCache();
        var afterReboot = await slowHarness.Service.GetCurrentStatusAsync();
        afterReboot.State.Should().Be(LocalLicenseState.Active);
    }

    [Fact]
    public async Task HasCachedEntitlement_reloads_SQLCipher_lease_written_by_another_process_after_TTL_without_restart()
    {
        var harness = new Harness(BaseNow);

        // 1. UI starts unlinked -> caches UnlinkedFree (Payload == null)
        (await harness.Service.GetCurrentStatusAsync()).State.Should().Be(LocalLicenseState.UnlinkedFree);
        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeFalse();

        // 2. Service process pairs and writes a verified Pro lease directly into SQLCipher
        await harness.SeedLinkedCloudAsync();
        var signed = harness.SignLease(
            FakeCloudSyncPort.FamilyId,
            FakeCloudSyncPort.DesktopDeviceId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi, DesktopEntitlementCodes.LiveSnapshot],
            BaseNow,
            BaseNow.AddDays(365),
            BaseNow.AddDays(7),
            BaseNow.AddDays(10));
        var payload = signed.Payload!;
        await harness.Leases.UpsertAsync(LicenseLease.Create(
            payload.FamilyId,
            payload.DesktopDeviceId,
            payload.PlanCode,
            payload.SchoolOrganizationName,
            payload.Entitlements,
            signed.SignedToken,
            BaseNow.UtcDateTime,
            BaseNow.AddDays(365).UtcDateTime,
            BaseNow.AddDays(7).UtcDateTime,
            BaseNow.AddDays(10).UtcDateTime,
            harness.Monotonic.Ticks.Ticks,
            BaseNow.UtcDateTime,
            BaseNow.UtcDateTime));

        // 3. Advance monotonic clock past CachedEvaluationTtl (16s): first call triggers background warm,
        //    next frame tick immediately sees Pro entitlement without restarting EduFocus.WPF!
        harness.AdvanceTime(TimeSpan.FromSeconds(16));
        _ = harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi);
        for (var i = 0; i < 20 && !harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi); i++)
        {
            await Task.Delay(10);
        }

        harness.Service.HasCachedEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi).Should().BeTrue();
    }

    private sealed class Harness
    {
        private readonly byte[] _hmacSecret = RandomNumberGenerator.GetBytes(32);

        public Harness(DateTimeOffset startNow)
        {
            Time = new ManualTimeProvider(startNow);
            Monotonic = new FakeMonotonicClock { Ticks = TimeSpan.FromMinutes(30) };
            Links = new FakeCloudLinkRepository();
            Leases = new InMemoryLicenseLeaseRepository();
            Sync = new FakeCloudSyncPort();
            Audits = new RecordingAuditLogRepository();
            Logger = new RecordingLogger();
            Correlation = new TestCorrelationContext();
            Verifier = new HmacTestTokenVerifier(_hmacSecret);

            Service = new LicenseEntitlementService(
                Links,
                Leases,
                Verifier,
                Sync,
                Monotonic,
                Audits,
                Correlation,
                Logger,
                Time,
                allowInsecureDevelopmentEndpoints: true);
        }

        public ManualTimeProvider Time { get; }
        public FakeMonotonicClock Monotonic { get; }
        public FakeCloudLinkRepository Links { get; }
        public InMemoryLicenseLeaseRepository Leases { get; }
        public FakeCloudSyncPort Sync { get; }
        public RecordingAuditLogRepository Audits { get; }
        public RecordingLogger Logger { get; }
        public TestCorrelationContext Correlation { get; }
        public ILicenseTokenVerifierPort Verifier { get; }
        public LicenseEntitlementService Service { get; }

        public void AdvanceTime(TimeSpan delta)
        {
            Time.Advance(delta);
            if (delta > TimeSpan.Zero)
                Monotonic.Ticks += delta;
        }

        public async Task SeedLinkedCloudAsync()
        {
            var now = Time.GetUtcNow().UtcDateTime;
            var link = CloudLink.CreateDefault(now);
            link.RecordConsent(now);
            link.BeginPairing(
                "https://cloud.example.com",
                FakeCloudSyncPort.SessionId,
                FakeCloudSyncPort.PairingCode,
                FakeCloudSyncPort.DesktopToken,
                now.AddMinutes(10),
                now);
            link.CompletePairing(
                FakeCloudSyncPort.FamilyId,
                FakeCloudSyncPort.DesktopDeviceId,
                now,
                now);
            await Links.AddAsync(link);
        }

        public CloudLicenseLeaseDto SignLease(
            Guid familyId,
            Guid desktopDeviceId,
            string planCode,
            string? orgName,
            IReadOnlyList<string> entitlements,
            DateTimeOffset issuedAt,
            DateTimeOffset subExp,
            DateTimeOffset leaseExp,
            DateTimeOffset graceExp)
        {
            var payload = new VerifiedLicensePayload(
                Version: 1,
                FamilyId: familyId,
                DesktopDeviceId: desktopDeviceId,
                PlanCode: planCode,
                SchoolOrganizationName: orgName,
                Entitlements: entitlements,
                IssuedAtUnixSeconds: issuedAt.ToUnixTimeSeconds(),
                SubscriptionExpiresUnixSeconds: subExp.ToUnixTimeSeconds(),
                LeaseExpiresUnixSeconds: leaseExp.ToUnixTimeSeconds(),
                GraceExpiresUnixSeconds: graceExp.ToUnixTimeSeconds());

            var token = HmacTestTokenVerifier.Sign(payload, _hmacSecret);
            return new CloudLicenseLeaseDto(token, payload, issuedAt);
        }
    }

    private sealed class InMemoryLicenseLeaseRepository : ILicenseLeaseRepository
    {
        private LicenseLease? _current;

        public Task<LicenseLease?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_current);

        public Task UpsertAsync(LicenseLease lease, CancellationToken cancellationToken = default)
        {
            _current = lease;
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _current = null;
            return Task.CompletedTask;
        }
    }

    private sealed class HmacTestTokenVerifier(byte[] secret) : ILicenseTokenVerifierPort
    {
        public static string Sign(VerifiedLicensePayload payload, byte[] key)
        {
            var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
            var payloadSeg = Base64Url.EncodeToString(jsonBytes);
            var signingInput = $"eflic_v1.{payloadSeg}";
            var mac = HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(signingInput));
            return $"{signingInput}.{Base64Url.EncodeToString(mac)}";
        }

        public VerifiedLicenseTokenResult VerifyAndParse(
            string? signedToken,
            Guid expectedFamilyId,
            Guid expectedDesktopDeviceId,
            DateTimeOffset nowUtc,
            long? maxObservedIssuedAtUnixSeconds = null)
        {
            if (string.IsNullOrWhiteSpace(signedToken))
                return new VerifiedLicenseTokenResult(false, false, null, "malformed_token");

            var parts = signedToken.Split('.');
            if (parts.Length != 3 || parts[0] != "eflic_v1")
                return new VerifiedLicenseTokenResult(false, false, null, "malformed_token");

            var expectedMac = HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
            var actualMac = Base64Url.DecodeFromChars(parts[2]);
            if (!CryptographicOperations.FixedTimeEquals(expectedMac, actualMac))
                return new VerifiedLicenseTokenResult(false, false, null, "invalid_signature");

            var payload = JsonSerializer.Deserialize<VerifiedLicensePayload>(Base64Url.DecodeFromChars(parts[1]))!;
            if (expectedFamilyId != Guid.Empty && payload.FamilyId != expectedFamilyId)
                return new VerifiedLicenseTokenResult(false, false, payload, "family_mismatch");
            if (expectedDesktopDeviceId != Guid.Empty && payload.DesktopDeviceId != expectedDesktopDeviceId)
                return new VerifiedLicenseTokenResult(false, false, payload, "device_mismatch");

            var nowUnix = nowUtc.ToUnixTimeSeconds();
            var floor = Math.Max(payload.IssuedAtUnixSeconds - 300, (maxObservedIssuedAtUnixSeconds ?? 0) - 300);
            if (nowUnix < floor)
                return new VerifiedLicenseTokenResult(false, false, payload, "clock_rollback");

            var graceEnd = Math.Max(payload.LeaseExpiresUnixSeconds, payload.GraceExpiresUnixSeconds);
            if (nowUnix > graceEnd || payload.SubscriptionExpiresUnixSeconds <= 0)
                return new VerifiedLicenseTokenResult(false, false, payload, "lease_expired");

            var inGrace = nowUnix > payload.LeaseExpiresUnixSeconds || nowUnix > payload.SubscriptionExpiresUnixSeconds;
            return new VerifiedLicenseTokenResult(true, inGrace, payload);
        }
    }
}
