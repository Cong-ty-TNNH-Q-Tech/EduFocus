using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Cloud;

namespace EduFocus.UseCases.Licensing;

/// <summary>
/// Offline-resilient Ed25519 license lease verifier and Pro entitlement engine
/// for EduFocus Desktop (ADR-25 §3.3, Issue #189).
/// <para>
/// Security guarantees:
/// 1. Every SQLCipher column on <see cref="LicenseLease"/> is verified against
///    the Ed25519-signed <c>eflic_v1</c> payload; any manual DB edit triggers
///    <see cref="AuditEventType.LicenseTamperDetected"/> and denies Pro features.
/// 2. Lease tokens are bound to the paired <c>FamilyId</c> and <c>DesktopDeviceId</c>,
///    preventing token replay from another machine.
/// 3. <see cref="IMonotonicClockPort"/> and persisted high-water-mark wall-clock
///    checks reject OS time-rollback attacks while preserving 7-day lease +
///    72-hour offline grace operation.
/// 4. Core local website/chatbot blocking, schedules, and Parent PIN protection
///    are never disabled when unlicensed.
/// </para>
/// </summary>
public sealed class LicenseEntitlementService : ILicenseEntitlementUseCase
{
    public static readonly TimeSpan ClockRollbackTolerance = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan HighWaterMarkPersistThreshold = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CachedEvaluationTtl = TimeSpan.FromSeconds(15);

    private readonly ICloudLinkRepository _links;
    private readonly ILicenseLeaseRepository _leases;
    private readonly ILicenseTokenVerifierPort _verifier;
    private readonly ICloudSyncPort _sync;
    private readonly IMonotonicClockPort _monotonicClock;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly bool _allowInsecureDevelopmentEndpoints;

    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly object _stateLock = new();

    private SessionAnchor? _sessionAnchor;
    private CachedEvaluation? _cachedEvaluation;
    private string? _lastTamperAuditFingerprint;
    private DateTimeOffset? _lastCloudRefreshAttemptUtc;
    private int _backgroundWarmInFlight;

    public LicenseEntitlementService(
        ICloudLinkRepository links,
        ILicenseLeaseRepository leases,
        ILicenseTokenVerifierPort verifier,
        ICloudSyncPort sync,
        IMonotonicClockPort monotonicClock,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        bool? allowInsecureDevelopmentEndpoints = null)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _leases = leases ?? throw new ArgumentNullException(nameof(leases));
        _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _monotonicClock = monotonicClock ?? throw new ArgumentNullException(nameof(monotonicClock));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _allowInsecureDevelopmentEndpoints = allowInsecureDevelopmentEndpoints ??
#if DEBUG
            true;
#else
            false;
#endif
    }

    public async Task<LocalLicenseStatusSnapshot> GetCurrentStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is null
            || !link.IsLinked
            || link.FamilyId is not { } familyId
            || link.DesktopDeviceId is not { } desktopDeviceId)
        {
            var unlinked = BuildUnlinkedFreeSnapshot();
            SetCachedEvaluation(unlinked, payload: null);
            return unlinked;
        }

        var lease = await _leases.GetAsync(cancellationToken).ConfigureAwait(false);
        if (lease is null)
        {
            var missing = BuildUnlicensedSnapshot("expired_unlicensed", null, warningCode: "no_local_lease");
            SetCachedEvaluation(missing, payload: null);
            return missing;
        }

        return await EvaluateStoredLeaseAsync(lease, familyId, desktopDeviceId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> HasEntitlementAsync(
        string entitlementCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entitlementCode))
            return false;

        var status = await GetCurrentStatusAsync(cancellationToken).ConfigureAwait(false);
        return status.HasEntitlement(entitlementCode.Trim());
    }

    public bool HasCachedEntitlement(string entitlementCode)
    {
        if (string.IsNullOrWhiteSpace(entitlementCode))
            return false;

        CachedEvaluation? cached;
        SessionAnchor? anchor;
        lock (_stateLock)
        {
            cached = _cachedEvaluation;
            anchor = _sessionAnchor;
        }

        var monotonicTicks = _monotonicClock.GetTickCount().Ticks;
        if (cached is null)
        {
            TriggerBackgroundWarmIfIdle();
            return false;
        }

        if (monotonicTicks < cached.EvaluatedAtMonotonicTicks
            || monotonicTicks - cached.EvaluatedAtMonotonicTicks >= CachedEvaluationTtl.Ticks)
        {
            TriggerBackgroundWarmIfIdle();
        }

        if (!cached.Snapshot.IsProActive || cached.Payload is not { } payload)
            return false;

        var wallNow = _timeProvider.GetUtcNow();
        var effectiveNow = wallNow;

        if (anchor is not null && monotonicTicks >= anchor.MonotonicTicks)
        {
            var elapsed = TimeSpan.FromTicks(monotonicTicks - anchor.MonotonicTicks);
            var projectedWallUtc = anchor.WallClockUtc + elapsed;
            if (wallNow + ClockRollbackTolerance < projectedWallUtc)
                return false;

            var projectedServerUtc = anchor.ServerClockUtc + elapsed;
            if (projectedServerUtc > effectiveNow)
                effectiveNow = projectedServerUtc;
        }

        if (cached.Snapshot.LastVerifiedAtUtc is { } lastVerifiedUtc)
        {
            var persistedFloor = new DateTimeOffset(DateTime.SpecifyKind(lastVerifiedUtc, DateTimeKind.Utc));
            if (wallNow + ClockRollbackTolerance < persistedFloor)
                return false;
        }

        var effectiveGraceEnd = Math.Max(payload.LeaseExpiresUnixSeconds, payload.GraceExpiresUnixSeconds);
        if (effectiveNow.ToUnixTimeSeconds() > effectiveGraceEnd)
            return false;

        return payload.Entitlements.Contains(entitlementCode.Trim(), StringComparer.Ordinal);
    }

    public async Task<LocalLicenseStatusSnapshot> RefreshFromCloudAsync(
        CancellationToken cancellationToken = default)
    {
        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (link is null
                || !link.IsLinked
                || string.IsNullOrWhiteSpace(link.DesktopToken)
                || link.FamilyId is not { } familyId
                || link.DesktopDeviceId is not { } desktopDeviceId)
            {
                var unlinked = BuildUnlinkedFreeSnapshot();
                SetCachedEvaluation(unlinked, payload: null);
                return unlinked;
            }

            if (!CloudUrlPolicy.TryNormalize(
                    link.CloudBaseUrl,
                    _allowInsecureDevelopmentEndpoints,
                    out var baseUrl,
                    out _)
                || baseUrl is null)
            {
                return await GetCurrentStatusAsync(cancellationToken).ConfigureAwait(false);
            }

            var remoteLease = await _sync
                .FetchLicenseLeaseAsync(baseUrl, link.DesktopToken, cancellationToken)
                .ConfigureAwait(false);

            lock (_stateLock)
            {
                _lastCloudRefreshAttemptUtc = _timeProvider.GetUtcNow();
            }

            if (remoteLease is null)
                return await GetCurrentStatusAsync(cancellationToken).ConfigureAwait(false);

            var wallNow = _timeProvider.GetUtcNow();
            var authoritativeNow = remoteLease.ServerTimeUtc > DateTimeOffset.UnixEpoch
                ? remoteLease.ServerTimeUtc
                : wallNow;
            var monotonicTicks = Math.Max(0L, _monotonicClock.GetTickCount().Ticks);

            var existing = await _leases.GetAsync(cancellationToken).ConfigureAwait(false);
            long? priorIssuedAtUnix = existing is not null
                ? ToUnixSeconds(existing.IssuedAtUtc)
                : null;

            // Verify the freshly downloaded Cloud lease against authoritative server time and
            // prior IssuedAtUtc (preventing token downgrade/replay) rather than a poisoned local
            // VerifiedWallClockUtc so online refresh heals NTP step-backs and slow local clocks (#232).
            var verification = _verifier.VerifyAndParse(
                remoteLease.SignedToken,
                familyId,
                desktopDeviceId,
                authoritativeNow,
                priorIssuedAtUnix);

            if (verification.Payload is null
                || (!verification.IsValid && !string.Equals(verification.ErrorCode, "lease_expired", StringComparison.Ordinal)))
            {
                var errorCode = verification.ErrorCode ?? "invalid_remote_lease";
                if (!string.Equals(errorCode, "clock_rollback", StringComparison.Ordinal))
                {
                    await AuditTamperOnceAsync(
                            $"remote:{errorCode}:{ComputeShortHash(remoteLease.SignedToken)}",
                            "Cloud returned a license lease token that failed local Ed25519 or device binding verification.",
                            wallNow.UtcDateTime,
                            new { errorCode, familyId, desktopDeviceId },
                            cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    _logger.Warning(
                        LogCategories.Cloud,
                        "Remote license refresh encountered clock skew relative to prior token issuance.");
                }

                return await GetCurrentStatusAsync(cancellationToken).ConfigureAwait(false);
            }

            var payload = verification.Payload;
            var persisted = LicenseLease.Create(
                payload.FamilyId,
                payload.DesktopDeviceId,
                payload.PlanCode,
                payload.SchoolOrganizationName,
                payload.Entitlements,
                remoteLease.SignedToken,
                FromUnixSecondsUtc(payload.IssuedAtUnixSeconds),
                FromUnixSecondsUtc(Math.Max(0L, payload.SubscriptionExpiresUnixSeconds)),
                FromUnixSecondsUtc(Math.Max(0L, payload.LeaseExpiresUnixSeconds)),
                FromUnixSecondsUtc(Math.Max(0L, payload.GraceExpiresUnixSeconds)),
                monotonicTicks,
                wallNow.UtcDateTime,
                wallNow.UtcDateTime);

            await _leases.UpsertAsync(persisted, cancellationToken).ConfigureAwait(false);

            lock (_stateLock)
            {
                _sessionAnchor = new SessionAnchor(persisted.SignedToken, wallNow, authoritativeNow, monotonicTicks);
                _lastTamperAuditFingerprint = null;
            }

            if (existing is null
                || !string.Equals(existing.PlanCode, persisted.PlanCode, StringComparison.Ordinal)
                || existing.LeaseExpiresAtUtc != persisted.LeaseExpiresAtUtc)
            {
                await WriteAuditBestEffortAsync(
                        AuditActor.System,
                        AuditEventType.LicenseRefreshed,
                        "Refreshed and verified Ed25519 offline license lease from Cloud Relay.",
                        wallNow.UtcDateTime,
                        new
                        {
                            plan = persisted.PlanCode,
                            isSchool = !string.IsNullOrWhiteSpace(persisted.SchoolOrganizationName),
                            leaseExpiresAtUtc = persisted.LeaseExpiresAtUtc,
                            entitlementCount = payload.Entitlements.Count,
                        },
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return await EvaluateStoredLeaseAsync(persisted, familyId, desktopDeviceId, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public async Task RefreshIfDueAsync(
        TimeSpan refreshInterval,
        CancellationToken cancellationToken = default)
    {
        if (refreshInterval <= TimeSpan.Zero)
            refreshInterval = TimeSpan.FromHours(1);

        var now = _timeProvider.GetUtcNow();
        lock (_stateLock)
        {
            if (_lastCloudRefreshAttemptUtc is { } lastAttempt
                && now - lastAttempt < TimeSpan.FromMinutes(5))
            {
                return;
            }
        }

        var lease = await _leases.GetAsync(cancellationToken).ConfigureAwait(false);
        if (lease is not null)
        {
            var lastUpdated = new DateTimeOffset(DateTime.SpecifyKind(lease.UpdatedAtUtc, DateTimeKind.Utc));
            var leaseExpiry = new DateTimeOffset(DateTime.SpecifyKind(lease.LeaseExpiresAtUtc, DateTimeKind.Utc));

            var age = now - lastUpdated;
            var timeUntilLeaseExpiry = leaseExpiry - now;
            if (age >= TimeSpan.Zero
                && age < refreshInterval
                && timeUntilLeaseExpiry > TimeSpan.FromHours(48))
            {
                return;
            }
        }

        try
        {
            await RefreshFromCloudAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CloudSyncException ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not refresh license lease from cloud ('{ex.Code}'); continuing on local offline lease.");
        }
    }

    public void InvalidateCache()
    {
        lock (_stateLock)
        {
            _cachedEvaluation = null;
            _sessionAnchor = null;
            _lastCloudRefreshAttemptUtc = null;
        }
    }

    public static string FormatPlanDisplayNameVi(string? planCode, string? schoolOrganizationName)
    {
        if (!string.IsNullOrWhiteSpace(schoolOrganizationName))
            return $"Gói Tập thể Nhà trường ({schoolOrganizationName.Trim()})";

        return (planCode?.Trim().ToLowerInvariant()) switch
        {
            "trial_family" => "Dùng thử Gia đình (14 ngày)",
            "b2c_family_monthly" => "Gói Gia đình Cá nhân (Theo tháng)",
            "b2c_family_yearly" => "Gói Gia đình Cá nhân (Theo năm)",
            "b2b_school_standard" => "Gói Tập thể Nhà trường",
            "free_local" => "Bảo vệ cục bộ Miễn phí (Chưa ghép nối Cloud)",
            _ => "Chưa kích hoạt / Đã hết hạn gói Pro"
        };
    }

    private async Task<LocalLicenseStatusSnapshot> EvaluateStoredLeaseAsync(
        LicenseLease lease,
        Guid expectedFamilyId,
        Guid expectedDesktopDeviceId,
        CancellationToken cancellationToken)
    {
        var wallNow = _timeProvider.GetUtcNow();
        var currentMonotonicTicks = Math.Max(0L, _monotonicClock.GetTickCount().Ticks);

        SessionAnchor? anchor;
        lock (_stateLock)
        {
            anchor = _sessionAnchor;
        }

        var effectiveNow = wallNow;
        var hasActiveAnchor = false;

        if (anchor is not null
            && string.Equals(anchor.SignedToken, lease.SignedToken, StringComparison.Ordinal)
            && currentMonotonicTicks >= anchor.MonotonicTicks)
        {
            hasActiveAnchor = true;
            var elapsed = TimeSpan.FromTicks(currentMonotonicTicks - anchor.MonotonicTicks);
            var projectedWallUtc = anchor.WallClockUtc + elapsed;

            if (wallNow + ClockRollbackTolerance < projectedWallUtc)
            {
                return await RejectForTamperAsync(
                        lease,
                        "clock_rollback",
                        "Detected OS wall-clock rollback relative to hardware monotonic clock during offline license evaluation.",
                        wallNow.UtcDateTime,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            var projectedServerUtc = anchor.ServerClockUtc + elapsed;
            if (projectedServerUtc > effectiveNow)
                effectiveNow = projectedServerUtc;
        }

        var persistedFloor = new DateTimeOffset(DateTime.SpecifyKind(lease.VerifiedWallClockUtc, DateTimeKind.Utc));
        if (wallNow + ClockRollbackTolerance < persistedFloor)
        {
            return await RejectForTamperAsync(
                    lease,
                    "clock_rollback",
                    "Detected OS wall-clock rollback behind persisted verified high-water timestamp.",
                    wallNow.UtcDateTime,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var issuedFloor = new DateTimeOffset(DateTime.SpecifyKind(lease.IssuedAtUtc, DateTimeKind.Utc));
        if (!hasActiveAnchor && persistedFloor < issuedFloor)
        {
            var compensatedNow = wallNow + (issuedFloor - persistedFloor);
            if (compensatedNow > effectiveNow)
                effectiveNow = compensatedNow;
        }

        var verification = _verifier.VerifyAndParse(
            lease.SignedToken,
            expectedFamilyId,
            expectedDesktopDeviceId,
            effectiveNow,
            ToUnixSeconds(lease.IssuedAtUtc));

        if (verification.Payload is { } verifiedPayload && !AreColumnsConsistentWithPayload(lease, verifiedPayload))
        {
            return await RejectForTamperAsync(
                    lease,
                    "db_column_mismatch",
                    "Local LicenseLeases columns did not match the Ed25519-signed token payload.",
                    wallNow.UtcDateTime,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        if (!verification.IsValid)
        {
            var errorCode = verification.ErrorCode ?? "invalid_signature";
            if (string.Equals(errorCode, "lease_expired", StringComparison.Ordinal)
                && verification.Payload is { } expiredPayload)
            {
                var expiredSnapshot = BuildExpiredFromPayload(expiredPayload, lease.VerifiedWallClockUtc, errorCode);
                SetCachedEvaluation(expiredSnapshot, payload: null);
                return expiredSnapshot;
            }

            return await RejectForTamperAsync(
                    lease,
                    errorCode,
                    $"Local license lease token failed Ed25519 verification ('{errorCode}').",
                    wallNow.UtcDateTime,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var payload = verification.Payload!;
        if (payload.Entitlements.Count == 0
            || string.Equals(payload.PlanCode, "expired_unlicensed", StringComparison.OrdinalIgnoreCase))
        {
            var unlicensed = BuildExpiredFromPayload(payload, lease.VerifiedWallClockUtc, "unlicensed_plan");
            SetCachedEvaluation(unlicensed, payload: null);
            return unlicensed;
        }

        lock (_stateLock)
        {
            if (_sessionAnchor is null
                || !string.Equals(_sessionAnchor.SignedToken, lease.SignedToken, StringComparison.Ordinal))
            {
                _sessionAnchor = new SessionAnchor(lease.SignedToken, wallNow, effectiveNow, currentMonotonicTicks);
            }
        }

        var verifiedWallUtc = lease.VerifiedWallClockUtc;
        if (wallNow.UtcDateTime >= lease.IssuedAtUtc
            && wallNow.UtcDateTime - lease.VerifiedWallClockUtc >= HighWaterMarkPersistThreshold)
        {
            verifiedWallUtc = wallNow.UtcDateTime;
            try
            {
                var advanced = lease.WithVerifiedClock(
                    currentMonotonicTicks,
                    verifiedWallUtc,
                    verifiedWallUtc);
                await _leases.UpsertAsync(advanced, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Warning(
                    LogCategories.Database,
                    $"Could not advance license high-water clock ({ex.GetType().Name}).");
            }
        }

        var state = verification.IsInGracePeriod
            ? LocalLicenseState.GracePeriod
            : LocalLicenseState.Active;

        var activeSnapshot = new LocalLicenseStatusSnapshot(
            state,
            payload.PlanCode,
            FormatPlanDisplayNameVi(payload.PlanCode, payload.SchoolOrganizationName),
            payload.SchoolOrganizationName,
            payload.Entitlements,
            FromUnixSecondsUtc(payload.IssuedAtUnixSeconds),
            FromUnixSecondsUtc(payload.SubscriptionExpiresUnixSeconds),
            FromUnixSecondsUtc(payload.LeaseExpiresUnixSeconds),
            FromUnixSecondsUtc(payload.GraceExpiresUnixSeconds),
            verifiedWallUtc,
            verification.IsInGracePeriod ? "offline_grace_period" : null);

        SetCachedEvaluation(activeSnapshot, payload);
        return activeSnapshot;
    }

    private async Task<LocalLicenseStatusSnapshot> RejectForTamperAsync(
        LicenseLease lease,
        string errorCode,
        string auditDescription,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var fingerprint = $"{errorCode}:{lease.Id:N}:{ComputeShortHash(lease.SignedToken)}:{lease.PlanCode}:{lease.EntitlementsCsv}:{ToUnixSeconds(lease.GraceExpiresAtUtc)}";
        await AuditTamperOnceAsync(
                fingerprint,
                auditDescription,
                occurredAtUtc,
                new
                {
                    errorCode,
                    leaseId = lease.Id,
                    planCode = lease.PlanCode,
                    desktopDeviceId = lease.DesktopDeviceId,
                },
                cancellationToken)
            .ConfigureAwait(false);

        var tampered = new LocalLicenseStatusSnapshot(
            LocalLicenseState.TamperedOrInvalid,
            "expired_unlicensed",
            "Bản quyền không hợp lệ (Cần làm mới từ Cloud)",
            null,
            [],
            null,
            null,
            null,
            null,
            occurredAtUtc,
            errorCode);

        SetCachedEvaluation(tampered, payload: null);
        return tampered;
    }

    private static bool AreColumnsConsistentWithPayload(LicenseLease lease, VerifiedLicensePayload payload)
    {
        if (lease.FamilyId != payload.FamilyId || lease.DesktopDeviceId != payload.DesktopDeviceId)
            return false;

        if (!string.Equals(lease.PlanCode, payload.PlanCode, StringComparison.Ordinal))
            return false;

        var dbOrg = string.IsNullOrWhiteSpace(lease.SchoolOrganizationName)
            ? null
            : lease.SchoolOrganizationName.Trim();
        var tokenOrg = string.IsNullOrWhiteSpace(payload.SchoolOrganizationName)
            ? null
            : payload.SchoolOrganizationName.Trim();
        if (!string.Equals(dbOrg, tokenOrg, StringComparison.Ordinal))
            return false;

        var dbEntitlements = LicenseLease.NormalizeEntitlementsCsv(lease.ParseEntitlements());
        var tokenEntitlements = LicenseLease.NormalizeEntitlementsCsv(payload.Entitlements);
        if (!string.Equals(dbEntitlements, tokenEntitlements, StringComparison.Ordinal))
            return false;

        return ToUnixSeconds(lease.IssuedAtUtc) == payload.IssuedAtUnixSeconds
            && ToUnixSeconds(lease.SubscriptionExpiresAtUtc) == Math.Max(0L, payload.SubscriptionExpiresUnixSeconds)
            && ToUnixSeconds(lease.LeaseExpiresAtUtc) == Math.Max(0L, payload.LeaseExpiresUnixSeconds)
            && ToUnixSeconds(lease.GraceExpiresAtUtc) == Math.Max(0L, payload.GraceExpiresUnixSeconds);
    }

    private async Task AuditTamperOnceAsync(
        string fingerprint,
        string description,
        DateTime occurredAtUtc,
        object metadata,
        CancellationToken cancellationToken)
    {
        lock (_stateLock)
        {
            if (string.Equals(_lastTamperAuditFingerprint, fingerprint, StringComparison.Ordinal))
                return;

            _lastTamperAuditFingerprint = fingerprint;
        }

        _logger.Warning(LogCategories.Security, $"{description} [{fingerprint.Split(':')[0]}]");

        var auditTimestamp = EnsureUtc(occurredAtUtc);
        await WriteAuditBestEffortAsync(
                AuditActor.System,
                AuditEventType.LicenseTamperDetected,
                description,
                auditTimestamp,
                metadata,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task WriteAuditBestEffortAsync(
        AuditActor actor,
        AuditEventType eventType,
        string description,
        DateTime occurredAtUtc,
        object metadata,
        CancellationToken cancellationToken)
    {
        try
        {
            var metadataJson = JsonSerializer.Serialize(metadata);
            await _auditLogs
                .AddAsync(
                    AuditLog.Record(
                        actor,
                        eventType,
                        description,
                        EnsureUtc(occurredAtUtc),
                        metadataJson,
                        _correlation.Current),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Warning(
                LogCategories.Database,
                $"Could not write license audit event '{eventType}' ({ex.GetType().Name}).");
        }
    }

    private void TriggerBackgroundWarmIfIdle()
    {
        if (Interlocked.CompareExchange(ref _backgroundWarmInFlight, 1, 0) != 0)
            return;

        _ = WarmCacheBestEffortAsync();
    }

    private async Task WarmCacheBestEffortAsync()
    {
        try
        {
            await GetCurrentStatusAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
        }
        finally
        {
            Interlocked.Exchange(ref _backgroundWarmInFlight, 0);
        }
    }

    private void SetCachedEvaluation(LocalLicenseStatusSnapshot snapshot, VerifiedLicensePayload? payload)
    {
        var evaluatedAtTicks = Math.Max(0L, _monotonicClock.GetTickCount().Ticks);
        lock (_stateLock)
        {
            _cachedEvaluation = new CachedEvaluation(snapshot, payload, evaluatedAtTicks);
        }
    }

    private static LocalLicenseStatusSnapshot BuildUnlinkedFreeSnapshot() =>
        new(
            LocalLicenseState.UnlinkedFree,
            "free_local",
            FormatPlanDisplayNameVi("free_local", null),
            null,
            [],
            null,
            null,
            null,
            null,
            null);

    private static LocalLicenseStatusSnapshot BuildUnlicensedSnapshot(
        string planCode,
        string? schoolOrganizationName,
        string? warningCode) =>
        new(
            LocalLicenseState.UnlicensedExpired,
            planCode,
            FormatPlanDisplayNameVi(planCode, schoolOrganizationName),
            schoolOrganizationName,
            [],
            null,
            null,
            null,
            null,
            null,
            warningCode);

    private static LocalLicenseStatusSnapshot BuildExpiredFromPayload(
        VerifiedLicensePayload payload,
        DateTime verifiedAtUtc,
        string warningCode) =>
        new(
            LocalLicenseState.UnlicensedExpired,
            payload.PlanCode,
            FormatPlanDisplayNameVi("expired_unlicensed", null),
            payload.SchoolOrganizationName,
            [],
            FromUnixSecondsUtc(payload.IssuedAtUnixSeconds),
            payload.SubscriptionExpiresUnixSeconds > 0 ? FromUnixSecondsUtc(payload.SubscriptionExpiresUnixSeconds) : null,
            payload.LeaseExpiresUnixSeconds > 0 ? FromUnixSecondsUtc(payload.LeaseExpiresUnixSeconds) : null,
            payload.GraceExpiresUnixSeconds > 0 ? FromUnixSecondsUtc(payload.GraceExpiresUnixSeconds) : null,
            verifiedAtUtc,
            warningCode);

    private static long ToUnixSeconds(DateTime utc) =>
        new DateTimeOffset(EnsureUtc(utc)).ToUnixTimeSeconds();

    private static DateTime FromUnixSecondsUtc(long unixSeconds) =>
        DateTimeOffset.FromUnixTimeSeconds(Math.Max(0L, unixSeconds)).UtcDateTime;

    private static DateTime EnsureUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static string ComputeShortHash(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }

    private sealed record SessionAnchor(
        string SignedToken,
        DateTimeOffset WallClockUtc,
        DateTimeOffset ServerClockUtc,
        long MonotonicTicks);

    private sealed record CachedEvaluation(
        LocalLicenseStatusSnapshot Snapshot,
        VerifiedLicensePayload? Payload,
        long EvaluatedAtMonotonicTicks);
}
