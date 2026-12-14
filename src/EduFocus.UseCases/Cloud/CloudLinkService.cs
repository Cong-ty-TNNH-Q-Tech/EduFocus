using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Drives the opt-in cloud relay link (UC15, UC18, ADR-20). Cloud is disabled
/// by default: status reads stay local and no HTTP request is made until the
/// parent has consented, opened Parent Mode and started pairing.
/// </summary>
public sealed class CloudLinkService : ICloudLinkUseCase
{
    public const string ConsentVersion = PrivacyNoticeVersion.Current;
    public const string ActivitySharingConsentVersion = PrivacyNoticeVersion.Current;

    private const string CloudDataDeletionConfirmation = "XÓA";

    private readonly ICloudLinkRepository _links;
    private readonly ICloudOutboxRepository _outbox;
    private readonly ICloudSyncPort _sync;
    private readonly IParentAuthorizer _authorizer;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ICloudExecutedCommandRepository? _executedCommands;
    private readonly Action? _onLinkChanged;
    private readonly ILicenseLeaseRepository? _licenseLeases;
    private readonly ILicenseEntitlementUseCase? _licenseEntitlements;
    private readonly ICloudTrustedDeviceRepository? _trustedDevices;
    private readonly SemaphoreSlim _mutationGate = new(1, 1);

    // LAN demos use http://<lan-ip>:8080; release builds must stay on TLS.
    private static bool AllowInsecureDevelopmentEndpoints =>
#if DEBUG
        true;
#else
        false;
#endif

    public CloudLinkService(
        ICloudLinkRepository links,
        ICloudOutboxRepository outbox,
        ICloudSyncPort sync,
        IParentAuthorizer authorizer,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        ICloudExecutedCommandRepository? executedCommands = null,
        Action? onLinkChanged = null,
        ILicenseLeaseRepository? licenseLeases = null,
        ILicenseEntitlementUseCase? licenseEntitlements = null,
        ICloudTrustedDeviceRepository? trustedDevices = null)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _executedCommands = executedCommands;
        _onLinkChanged = onLinkChanged;
        _licenseLeases = licenseLeases;
        _licenseEntitlements = licenseEntitlements;
        _trustedDevices = trustedDevices;
    }

    public async Task<CloudLinkStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is null)
            return EmptySnapshot();

        if (!link.IsEnabled || string.IsNullOrEmpty(link.DesktopToken) || !TryGetBaseUrl(link, out var baseUrl))
        {
            var localTrusted = await LoadTrustedDeviceDtosAsync(remoteKeys: null, cancellationToken)
                .ConfigureAwait(false);
            return ToSnapshot(link, [], 0, remoteChecked: false, localTrusted);
        }

        var observedToken = link.DesktopToken;
        try
        {
            var (remote, latestLink) = await RefreshAsync(link, baseUrl, cancellationToken).ConfigureAwait(false);
            return ToSnapshot(latestLink, remote.Devices, remote.PendingSyncEvents, remoteChecked: true, remote.TrustedSnapshotDevices);
        }
        catch (CloudSyncException ex)
        {
            CloudLink effectiveLink = link;
            DateTime? revokedAtUtc = null;

            if (ex.Code is CloudErrorCodes.Unauthorized or CloudErrorCodes.NotFound)
            {
                await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
                    if (latest is not null
                        && latest.IsEnabled
                        && string.Equals(latest.DesktopToken, observedToken, StringComparison.Ordinal))
                    {
                        var now = UtcNow(latest);
                        await ClearCloudOutboxAsync(cancellationToken).ConfigureAwait(false);
                        latest.Unlink(now);
                        latest.RecordError(
                            "Liên kết cloud đã bị thu hồi hoặc xóa trên máy chủ. Hãy ghép nối lại nếu vẫn muốn nhận thông báo.",
                            now);
                        await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                        effectiveLink = latest;
                        revokedAtUtc = now;
                    }
                    else if (latest is not null)
                    {
                        effectiveLink = latest;
                    }
                }
                finally
                {
                    _mutationGate.Release();
                }

                if (revokedAtUtc is { } auditNow)
                {
                    _onLinkChanged?.Invoke();
                    await WriteAuditAsync(
                            AuditActor.System,
                            AuditEventType.CloudLinkRevoked,
                            "Cloud server rejected the desktop token; the local link was cleared.",
                            auditNow,
                            new { reason = ex.Code },
                            cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            else
            {
                var now = UtcNow(link);
                await _links
                    .TryRecordErrorAsync(observedToken!, ex.Message, now, cancellationToken)
                    .ConfigureAwait(false);
                var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
                if (latest is not null)
                {
                    effectiveLink = latest;
                }
                else
                {
                    link.RecordError(ex.Message, now);
                }
            }

            _logger.Warning(LogCategories.Cloud, $"Cloud status refresh failed with code '{ex.Code}'.");
            var fallbackTrusted = await LoadTrustedDeviceDtosAsync(remoteKeys: null, cancellationToken)
                .ConfigureAwait(false);
            return ToSnapshot(effectiveLink, [], 0, remoteChecked: false, fallbackTrusted);
        }
    }

    public async Task AcceptConsentAsync(CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized("Accept cloud relay consent");

        DateTime now;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            now = link is null ? UtcNow() : UtcNow(link);

            if (link is null)
            {
                link = CloudLink.CreateDefault(now);
                link.RecordConsent(now, ConsentVersion);
                await _links.AddAsync(link, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                link.RecordConsent(now, ConsentVersion);
                await _links.UpdateAsync(link, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _mutationGate.Release();
        }

        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.CloudConsentRecorded,
                "Parent accepted the optional cloud relay consent.",
                now,
                new { version = ConsentVersion },
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RevokeConsentAsync(CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized("Revoke cloud relay consent");

        var existing = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (existing is null)
            return;

        if (existing.IsEnabled)
        {
            // Keep both the link and the consent until the server confirms the
            // revoke; otherwise the token would be lost with no way to retry.
            await UnlinkAsync(deleteCloudData: false, cancellationToken).ConfigureAwait(false);
        }

        DateTime now;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false) ?? existing;
            now = UtcNow(link);
            link.RevokeConsent(now);
            await _links.UpdateAsync(link, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _mutationGate.Release();
        }
        _onLinkChanged?.Invoke();

        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.CloudConsentRevoked,
                "Parent revoked the optional cloud relay consent.",
                now,
                null,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<CloudPairingInfo> EnableAsync(
        CloudLinkOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        _authorizer.EnsureAuthorized("Enable cloud relay");

        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is null || !link.HasConsent)
        {
            throw new InvalidOperationException(
                "Bạn cần đọc và đồng ý chính sách cloud trước khi bật thông báo cho điện thoại.");
        }

        if (!CloudUrlPolicy.TryNormalize(
                options.CloudBaseUrl,
                AllowInsecureDevelopmentEndpoints,
                out var baseUrl,
                out var urlError))
        {
            throw new ArgumentException(urlError, nameof(options));
        }

        var desktopName = options.DesktopName?.Trim();
        if (string.IsNullOrWhiteSpace(desktopName) || desktopName.Length > 128)
            throw new ArgumentException("Tên thiết bị không hợp lệ.", nameof(options));

        var platform = string.IsNullOrWhiteSpace(options.Platform) ? "windows" : options.Platform.Trim();
        if (platform.Length > 32)
            throw new ArgumentException("Nền tảng không hợp lệ.", nameof(options));

        var appVersion = options.AppVersion?.Trim();
        if (appVersion is { Length: > 32 })
            throw new ArgumentException("Phiên bản ứng dụng không hợp lệ.", nameof(options));

        var now = UtcNow(link);
        if (link.HasActivePairing(now))
        {
            throw new InvalidOperationException(
                "Đang có phiên ghép nối còn hiệu lực. Hãy dùng mã hiện tại hoặc đợi phiên hết hạn.");
        }

        var request = new CloudPairingRequest(
            desktopName,
            platform,
            string.IsNullOrEmpty(appVersion) ? null : appVersion,
            ResolveTimeZoneId(options.TimeZoneId),
            ComputeInstallationId(link.Id.Value));

        var normalizedBaseUrl = baseUrl!.ToString().TrimEnd('/');
        var attachingAdditionalPhone = link.IsLinked
            && !string.IsNullOrEmpty(link.DesktopToken)
            && TryGetBaseUrl(link, out var currentBaseUrl)
            && string.Equals(
                currentBaseUrl.ToString().TrimEnd('/'),
                normalizedBaseUrl,
                StringComparison.OrdinalIgnoreCase);

        CloudPairingSession session;
        if (attachingAdditionalPhone)
        {
            try
            {
                session = await _sync
                    .CreatePairingSessionAsync(baseUrl!, request, link.DesktopToken, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (CloudSyncException ex) when (ex.Code is CloudErrorCodes.Unauthorized or CloudErrorCodes.NotFound)
            {
                attachingAdditionalPhone = false;
                session = await _sync
                    .CreatePairingSessionAsync(baseUrl!, request, existingDesktopToken: null, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        else
        {
            session = await _sync
                .CreatePairingSessionAsync(baseUrl!, request, cancellationToken)
                .ConfigureAwait(false);
        }

        if (session.SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(session.Code)
            || string.IsNullOrWhiteSpace(session.DesktopToken)
            || session.ExpiresAtUtc <= now)
        {
            throw new CloudSyncException(
                CloudErrorCodes.InvalidResponse,
                "Máy chủ cloud trả về phiên ghép nối không hợp lệ.");
        }

        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (latest is null || !latest.HasConsent)
            {
                throw new InvalidOperationException(
                    "Bạn cần đọc và đồng ý chính sách cloud trước khi bật thông báo cho điện thoại.");
            }

            now = UtcNow(latest);
            if (attachingAdditionalPhone
                && latest.IsLinked
                && string.Equals(session.DesktopToken, latest.DesktopToken, StringComparison.Ordinal))
            {
                latest.BeginAdditionalPhonePairing(
                    session.SessionId,
                    session.Code,
                    session.ExpiresAtUtc,
                    now);
            }
            else
            {
                // A new pairing starts a new link; queued events belong to the old one
                // and must never be uploaded into a different family.
                await ClearCloudOutboxAsync(cancellationToken).ConfigureAwait(false);

                latest.BeginPairing(
                    normalizedBaseUrl,
                    session.SessionId,
                    session.Code,
                    session.DesktopToken,
                    session.ExpiresAtUtc,
                    now);
            }

            await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _mutationGate.Release();
        }
        _onLinkChanged?.Invoke();

        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.CloudPairingCodeCreated,
                "Parent started cloud pairing and a pairing code was issued.",
                now,
                new { sessionId = session.SessionId, expiresAtUtc = session.ExpiresAtUtc },
                cancellationToken)
            .ConfigureAwait(false);

        _logger.Info(
            LogCategories.Cloud,
            $"Cloud pairing session {session.SessionId:D} created for host '{baseUrl!.Host}'.");

        var qrPayload = string.IsNullOrWhiteSpace(session.PairingUri)
            ? PairingPayload(baseUrl!.ToString(), session.SessionId, session.Code)
            : session.PairingUri;

        return new CloudPairingInfo(
            session.SessionId,
            session.Code.Trim().ToUpperInvariant(),
            session.ExpiresAtUtc,
            qrPayload,
            baseUrl!.ToString().TrimEnd('/'));
    }

    public async Task SetActivitySharingAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized(
            enabled ? "Enable cloud activity sharing" : "Disable cloud activity sharing");

        DateTime now;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (link is null)
            {
                if (!enabled)
                    return;

                throw new InvalidOperationException(
                    "Hãy ghép nối điện thoại với cloud trước khi chia sẻ tên ứng dụng và trang web.");
            }

            now = UtcNow(link);
            if (enabled)
                link.RecordActivitySharingConsent(now, ActivitySharingConsentVersion);
            else
                link.RevokeActivitySharingConsent(now);

            await _links.UpdateAsync(link, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _mutationGate.Release();
        }

        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.CloudActivitySharingChanged,
                enabled
                    ? "Parent opted in to sharing app and website names through the cloud relay."
                    : "Parent opted out of sharing app and website names through the cloud relay.",
                now,
                new { version = ActivitySharingConsentVersion, enabled },
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetSnapshotConsentAsync(
        bool screenEnabled,
        bool webcamEnabled,
        CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized(
            (screenEnabled || webcamEnabled)
                ? "Enable remote live snapshot consent"
                : "Disable remote live snapshot consent");

        CloudLink link;
        DateTime now;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (latest is null || !latest.IsLinked || !latest.HasConsent)
            {
                if (!screenEnabled && !webcamEnabled)
                    return;

                throw new InvalidOperationException(
                    "Hãy ghép nối điện thoại với Cloud Relay trước khi cấp quyền xem nhanh màn hình hoặc webcam.");
            }

            link = latest;
            now = UtcNow(link);
            link.SetSnapshotConsent(screenEnabled, webcamEnabled, now, ConsentVersion);
            await _links.UpdateAsync(link, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _mutationGate.Release();
        }
        _onLinkChanged?.Invoke();

        if ((screenEnabled || webcamEnabled)
            && _trustedDevices is not null
            && !string.IsNullOrEmpty(link.DesktopToken)
            && TryGetBaseUrl(link, out var consentBaseUrl))
        {
            try
            {
                var remoteStatus = await _sync
                    .GetLinkStatusAsync(consentBaseUrl, link.DesktopToken, cancellationToken)
                    .ConfigureAwait(false);
                if (remoteStatus.Linked)
                {
                    _ = await ReconcileTrustedSnapshotKeysAsync(
                            consentBaseUrl,
                            link.DesktopToken,
                            remoteStatus.Devices,
                            now,
                            allowParentAuthorizedInitialBootstrap: true,
                            newlyPairedMobileDeviceId: null,
                            cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not bootstrap initial paired phone snapshot key during Parent Mode consent ({ex.GetType().Name}).");
            }
        }

        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.SnapshotConsentChanged,
                (screenEnabled || webcamEnabled)
                    ? "Parent updated opt-in remote live snapshot consent."
                    : "Parent revoked all remote live snapshot consent.",
                now,
                new
                {
                    version = ConsentVersion,
                    screenEnabled,
                    webcamEnabled,
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task ApproveTrustedSnapshotKeyAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized("Approve rotated mobile snapshot key");
        if (deviceId == Guid.Empty)
            throw new ArgumentException("DeviceId is required.", nameof(deviceId));
        if (_trustedDevices is null)
            return;

        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is null || !link.IsLinked || string.IsNullOrEmpty(link.DesktopToken) || !TryGetBaseUrl(link, out var baseUrl))
        {
            throw new InvalidOperationException("Chưa có liên kết Cloud Relay hợp lệ để phê duyệt khóa mã hóa.");
        }

        var remoteKeys = await _sync
            .GetFamilySnapshotKeysAsync(baseUrl, link.DesktopToken, cancellationToken)
            .ConfigureAwait(false);
        var target = remoteKeys.FirstOrDefault(k => k.DeviceId == deviceId);
        if (target is null || !TryValidateAndComputeFingerprint(target.PublicKeyBase64, out var computedFingerprint))
        {
            throw new InvalidOperationException("Không tìm thấy khóa mã hóa X25519 hợp lệ trên máy chủ cho thiết bị này.");
        }

        var now = UtcNow();
        var existing = await _trustedDevices.GetByDeviceIdAsync(deviceId, cancellationToken).ConfigureAwait(false);
        var updated = existing is null
            ? CloudTrustedDevice.PinNew(
                deviceId,
                target.DisplayName,
                target.Platform,
                target.PublicKeyBase64,
                computedFingerprint,
                now,
                approvedByParent: true)
            : existing.ApproveRotatedKey(
                target.PublicKeyBase64,
                computedFingerprint,
                target.DisplayName,
                now);

        await _trustedDevices.UpsertAsync(updated, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
                AuditActor.Parent,
                AuditEventType.SnapshotRecipientKeyPinned,
                "Parent explicitly approved an X25519 live snapshot public key in Parent Mode.",
                now,
                new
                {
                    deviceId,
                    displayName = updated.DisplayName,
                    shortFingerprint = ShortFingerprint(computedFingerprint),
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UnlinkAsync(bool deleteCloudData, CancellationToken cancellationToken = default)
    {
        _authorizer.EnsureAuthorized("Unlink the cloud relay");

        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is null)
            return;

        CloudSyncException? remoteFailure = null;
        var token = link.DesktopToken;

        if (link.IsEnabled && !string.IsNullOrEmpty(token) && TryGetBaseUrl(link, out var baseUrl))
        {
            try
            {
                if (deleteCloudData)
                {
                    await _sync.DeleteFamilyAsync(baseUrl, token, cancellationToken).ConfigureAwait(false);
                }
                else if (link.DesktopDeviceId is { } deviceId)
                {
                    await _sync.RevokeDeviceAsync(baseUrl, token, deviceId, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _sync.RevokeCurrentDeviceAsync(baseUrl, token, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (CloudSyncException ex) when (
                ex.Code == CloudErrorCodes.NotFound
                || ex.Code == CloudErrorCodes.Unauthorized
                || ex.StatusCode is 401 or 404)
            {
                // The family, device, or bearer token is already revoked on the server.
            }
            catch (CloudSyncException ex)
            {
                remoteFailure = ex;
            }
        }

        DateTime now;
        if (remoteFailure is not null)
        {
            // Keep the token and identifiers so the parent can retry the remote
            // revoke or deletion later; only a confirmed unlink is local-only.
            await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false) ?? link;
                now = UtcNow(latest);
                if (string.Equals(latest.DesktopToken, token, StringComparison.Ordinal))
                {
                    latest.RecordError(
                        "Chưa thu hồi được liên kết trên máy chủ cloud. Liên kết vẫn được giữ trên máy này; hãy thử lại khi có mạng.",
                        now);
                    await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                _mutationGate.Release();
            }

            await WriteAuditAsync(
                    AuditActor.Parent,
                    deleteCloudData ? AuditEventType.CloudDataDeletionRequested : AuditEventType.CloudLinkRevoked,
                    deleteCloudData
                        ? "Parent requested deletion of all cloud relay data but the server did not confirm."
                        : "Parent requested unlinking but the server did not confirm.",
                    now,
                    new { remoteConfirmed = false, deleteCloudData, code = remoteFailure.Code },
                    cancellationToken)
                .ConfigureAwait(false);

            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud unlink failed ('{remoteFailure.Code}'); the link and its outbox were kept for retry.");

            throw new CloudSyncException(
                remoteFailure.Code,
                deleteCloudData
                    ? "Chưa xóa được dữ liệu trên máy chủ cloud. Liên kết vẫn được giữ trên máy này; hãy thử lại khi có mạng."
                    : "Chưa thu hồi được token trên máy chủ cloud. Liên kết vẫn được giữ trên máy này; hãy thử lại khi có mạng.",
                remoteFailure.IsNetworkError,
                remoteFailure.StatusCode);
        }

        var didUnlink = false;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            now = latest is null ? UtcNow(link) : UtcNow(latest);
            if (latest is not null && string.Equals(latest.DesktopToken, token, StringComparison.Ordinal))
            {
                await ClearCloudOutboxAsync(cancellationToken).ConfigureAwait(false);
                latest.Unlink(now);
                await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                didUnlink = true;
            }
        }
        finally
        {
            _mutationGate.Release();
        }

        if (didUnlink)
            _onLinkChanged?.Invoke();

        await WriteAuditAsync(
                AuditActor.Parent,
                deleteCloudData ? AuditEventType.CloudDataDeletionRequested : AuditEventType.CloudLinkRevoked,
                deleteCloudData
                    ? "Parent requested deletion of all cloud relay data."
                    : "Parent unlinked the cloud relay from this desktop.",
                now,
                new { remoteConfirmed = true, confirmation = deleteCloudData ? CloudDataDeletionConfirmation : null },
                cancellationToken)
            .ConfigureAwait(false);

        _logger.Info(
            LogCategories.Cloud,
            deleteCloudData
                ? "Cloud data deletion confirmed; the local link and outbox were cleared."
                : "Cloud link removed and its outbox cleared.");
    }

    private async Task<(RemoteSnapshot Remote, CloudLink EffectiveLink)> RefreshAsync(
        CloudLink link,
        Uri baseUrl,
        CancellationToken cancellationToken)
    {
        var now = UtcNow(link);
        var token = link.DesktopToken!;

        if (link.PairingSessionId is { } sessionId)
        {
            var status = await _sync
                .GetPairingSessionStatusAsync(baseUrl, sessionId, token, cancellationToken)
                .ConfigureAwait(false);

            switch (status.Status)
            {
                case CloudPairingStatus.Claimed:
                {
                    var remote = await _sync
                        .GetLinkStatusAsync(baseUrl, token, cancellationToken)
                        .ConfigureAwait(false);

                    if (!remote.Linked
                        || remote.FamilyId is not { } familyId
                        || remote.DeviceId is not { } deviceId)
                    {
                        throw new CloudSyncException(
                            CloudErrorCodes.InvalidResponse,
                            "Máy chủ cloud trả về liên kết không hợp lệ.");
                    }

                    var isParentAuthenticated = _authorizer.IsAuthenticated;
                    var completedNow = false;
                    await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
                        if (latest is null
                            || !latest.IsEnabled
                            || !string.Equals(latest.DesktopToken, token, StringComparison.Ordinal))
                        {
                            return (RemoteSnapshot.Empty, latest ?? link);
                        }

                        if (latest is { IsLinked: true, PairingSessionId: null })
                        {
                            link = latest;
                        }
                        else if (latest.PairingSessionId == sessionId)
                        {
                            now = UtcNow(latest);
                            latest.CompletePairing(
                                familyId,
                                deviceId,
                                status.ClaimedAtUtc ?? remote.LinkedAtUtc ?? now,
                                now,
                                ActivitySharingConsentVersion);
                            if (remote.LastSyncAtUtc is { } firstSync)
                                latest.RecordSync(firstSync, now);

                            await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                            link = latest;
                            completedNow = true;
                        }
                        else
                        {
                            return (RemoteSnapshot.Empty, latest);
                        }
                    }
                    finally
                    {
                        _mutationGate.Release();
                    }

                    if (completedNow)
                    {
                        if (_licenseEntitlements is not null)
                        {
                            try
                            {
                                await _licenseEntitlements.RefreshFromCloudAsync(cancellationToken).ConfigureAwait(false);
                            }
                            catch (Exception ex) when (ex is not OperationCanceledException)
                            {
                                _logger.Warning(
                                    LogCategories.Cloud,
                                    $"Initial Ed25519 license lease fetch after pairing failed ({ex.GetType().Name}).");
                            }
                        }

                        _onLinkChanged?.Invoke();
                        await WriteAuditAsync(
                                isParentAuthenticated ? AuditActor.Parent : AuditActor.System,
                                AuditEventType.CloudLinkEnabled,
                                isParentAuthenticated
                                    ? "Parent paired a phone with the optional cloud relay."
                                    : "Completed pending phone pairing with the optional cloud relay in the background.",
                                now,
                                new
                                {
                                    mobileDeviceName = status.MobileDeviceName,
                                    consentVersion = link.ConsentVersion ?? ConsentVersion,
                                    activitySharingEnabled = link.HasActivitySharingConsent,
                                    activitySharingConsentVersion = link.HasActivitySharingConsent
                                        ? link.ActivitySharingConsentVersion ?? ActivitySharingConsentVersion
                                        : null,
                                    completedInBackground = !isParentAuthenticated,
                                },
                                cancellationToken)
                            .ConfigureAwait(false);
                    }

                    var trusted = await ReconcileTrustedSnapshotKeysAsync(
                            baseUrl,
                            token,
                            remote.Devices,
                            now,
                            allowParentAuthorizedInitialBootstrap: isParentAuthenticated,
                            newlyPairedMobileDeviceId: status.MobileDeviceId,
                            cancellationToken)
                        .ConfigureAwait(false);

                    // The phone registers its snapshot key right after claiming the code; give that
                    // upload a short grace period so pairing alone is enough for remote snapshots.
                    if (isParentAuthenticated && status.MobileDeviceId is { } pairedMobileDeviceId)
                    {
                        for (var attempt = 0; attempt < 3; attempt++)
                        {
                            if (trusted.Any(d => d.DeviceId == pairedMobileDeviceId && !d.HasRemoteKeyConflict))
                                break;

                            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
                            trusted = await ReconcileTrustedSnapshotKeysAsync(
                                    baseUrl,
                                    token,
                                    remote.Devices,
                                    now,
                                    allowParentAuthorizedInitialBootstrap: true,
                                    newlyPairedMobileDeviceId: pairedMobileDeviceId,
                                    cancellationToken)
                                .ConfigureAwait(false);
                        }
                    }

                    return (new RemoteSnapshot(remote.Devices.Select(ToDto).ToList(), remote.PendingSyncEvents, trusted), link);
                }

                case CloudPairingStatus.Expired:
                case CloudPairingStatus.Cancelled:
                {
                    var changed = false;
                    var remainedLinked = false;
                    await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
                        if (latest is null
                            || !latest.IsEnabled
                            || !string.Equals(latest.DesktopToken, token, StringComparison.Ordinal)
                            || latest.PairingSessionId != sessionId)
                        {
                            return (RemoteSnapshot.Empty, latest ?? link);
                        }

                        now = UtcNow(latest);
                        if (latest.IsLinked)
                        {
                            latest.ClearActivePairing(now);
                            await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                            link = latest;
                            changed = true;
                            remainedLinked = true;
                        }
                        else
                        {
                            await ClearCloudOutboxAsync(cancellationToken).ConfigureAwait(false);
                            latest.Unlink(now);
                            await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                            link = latest;
                            changed = true;
                        }
                    }
                    finally
                    {
                        _mutationGate.Release();
                    }

                    if (changed)
                        _onLinkChanged?.Invoke();
                    if (remainedLinked)
                        break;

                    return (RemoteSnapshot.Empty, link);
                }

                default:
                    return (RemoteSnapshot.Empty, link);
            }
        }

        if (!link.IsLinked)
            return (RemoteSnapshot.Empty, link);

        var linkStatus = await _sync
            .GetLinkStatusAsync(baseUrl, token, cancellationToken)
            .ConfigureAwait(false);

        if (!linkStatus.Linked)
        {
            var revoked = false;
            await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var latest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
                if (latest is not null
                    && latest.IsEnabled
                    && string.Equals(latest.DesktopToken, token, StringComparison.Ordinal))
                {
                    now = UtcNow(latest);
                    await ClearCloudOutboxAsync(cancellationToken).ConfigureAwait(false);
                    latest.Unlink(now);
                    await _links.UpdateAsync(latest, cancellationToken).ConfigureAwait(false);
                    link = latest;
                    revoked = true;
                }
                else if (latest is not null)
                {
                    link = latest;
                }
            }
            finally
            {
                _mutationGate.Release();
            }

            if (revoked)
            {
                _onLinkChanged?.Invoke();
                await WriteAuditAsync(
                        AuditActor.System,
                        AuditEventType.CloudLinkRevoked,
                        "The cloud relay no longer lists this desktop; the local link was cleared.",
                        now,
                        null,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return (RemoteSnapshot.Empty, link);
        }

        if (linkStatus.LastSyncAtUtc is { } lastSync && link.LastSyncAtUtc != lastSync)
        {
            await _links
                .TryRecordSyncAsync(token, lastSync, now, cancellationToken)
                .ConfigureAwait(false);
        }
        else if (link.LastError is not null)
        {
            await _links
                .TryRecordErrorAsync(token, null, now, cancellationToken)
                .ConfigureAwait(false);
        }

        var refreshedLatest = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (refreshedLatest is not null)
            link = refreshedLatest;

        var trustedDevices = await ReconcileTrustedSnapshotKeysAsync(
                baseUrl,
                token,
                linkStatus.Devices,
                now,
                allowParentAuthorizedInitialBootstrap: false,
                newlyPairedMobileDeviceId: null,
                cancellationToken)
            .ConfigureAwait(false);
        return (new RemoteSnapshot(linkStatus.Devices.Select(ToDto).ToList(), linkStatus.PendingSyncEvents, trustedDevices), link);
    }

    private CloudLinkStatusSnapshot ToSnapshot(
        CloudLink link,
        IReadOnlyList<CloudLinkedDevice> devices,
        int pendingSyncEvents,
        bool remoteChecked,
        IReadOnlyList<TrustedSnapshotDeviceDto>? trustedSnapshotDevices = null)
    {
        return new CloudLinkStatusSnapshot(
            link.IsEnabled,
            link.HasConsent,
            link.ConsentAcceptedAtUtc,
            link.CloudBaseUrl,
            link.IsLinked,
            link.FamilyId,
            link.DesktopDeviceId,
            link.LinkedAtUtc,
            link.LastSyncAtUtc,
            link.LastError,
            GetActivePairing(link),
            devices,
            pendingSyncEvents,
            remoteChecked,
            link.HasActivitySharingConsent,
            link.ActivitySharingConsentAtUtc,
            link.ConsentVersion,
            link.ActivitySharingConsentVersion,
            link.HasScreenSnapshotConsent,
            link.HasWebcamSnapshotConsent,
            link.ScreenSnapshotConsentAtUtc,
            link.WebcamSnapshotConsentAtUtc,
            trustedSnapshotDevices ?? []);
    }

    private static CloudLinkStatusSnapshot EmptySnapshot() =>
        new(
            false,
            false,
            null,
            null,
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            [],
            0,
            false,
            false,
            null);

    private CloudPairingInfo? GetActivePairing(CloudLink link)
    {
        if (!link.HasActivePairing(UtcNow(link))
            || link.PairingSessionId is not { } sessionId
            || link.PairingCode is not { } code
            || link.PairingExpiresAtUtc is not { } expiresAtUtc
            || string.IsNullOrWhiteSpace(link.CloudBaseUrl))
        {
            return null;
        }

        return new CloudPairingInfo(
            sessionId,
            code,
            expiresAtUtc,
            PairingPayload(link.CloudBaseUrl, sessionId, code),
            link.CloudBaseUrl);
    }

    private string ResolveTimeZoneId(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
            return requested.Trim();

        var local = _timeProvider.LocalTimeZone;
        return TimeZoneInfo.TryConvertWindowsIdToIanaId(local.Id, out var iana)
            && !string.IsNullOrWhiteSpace(iana)
                ? iana
                : local.Id;
    }

    private static string ComputeInstallationId(Guid cloudLinkId)
    {
        var machine = Environment.MachineName?.Trim().ToUpperInvariant() ?? "WINDOWS";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"edufocus-desktop-install:{cloudLinkId:D}:{machine}"));
        return Convert.ToHexStringLower(bytes);
    }

    private static string PairingPayload(string cloudBaseUrl, Guid sessionId, string code)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(cloudBaseUrl.TrimEnd('/')))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return $"edufocus://pair?v=1&u={encoded}&s={sessionId:D}&c={code}";
    }

    private static bool TryGetBaseUrl(CloudLink link, out Uri baseUrl)
    {
        if (CloudUrlPolicy.TryNormalize(
                link.CloudBaseUrl,
                AllowInsecureDevelopmentEndpoints,
                out var normalized,
                out _)
            && normalized is not null)
        {
            baseUrl = normalized;
            return true;
        }

        baseUrl = null!;
        return false;
    }

    private static CloudLinkedDevice ToDto(CloudRemoteDevice device) =>
        new(device.Id, device.Kind, device.Name, device.Platform, device.IsRevoked);

    private async Task ClearCloudOutboxAsync(CancellationToken cancellationToken)
    {
        var removed = await _outbox.ClearAllAsync(cancellationToken).ConfigureAwait(false);
        if (removed > 0)
        {
            _logger.Info(LogCategories.Cloud, $"Cloud outbox cleared with {removed} event(s).");
        }

        if (_executedCommands is not null)
        {
            await _executedCommands.ClearAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_licenseLeases is not null)
        {
            await _licenseLeases.ClearAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_trustedDevices is not null)
        {
            await _trustedDevices.ClearAsync(cancellationToken).ConfigureAwait(false);
        }

        _licenseEntitlements?.InvalidateCache();
    }

    private async Task<IReadOnlyList<TrustedSnapshotDeviceDto>> ReconcileTrustedSnapshotKeysAsync(
        Uri baseUrl,
        string desktopToken,
        IReadOnlyList<CloudRemoteDevice> remoteDevices,
        DateTime nowUtc,
        bool allowParentAuthorizedInitialBootstrap,
        Guid? newlyPairedMobileDeviceId,
        CancellationToken cancellationToken)
    {
        if (_trustedDevices is null)
            return [];

        IReadOnlyList<CloudRemoteSnapshotKey>? remoteKeys = null;
        try
        {
            var revokedIds = remoteDevices
                .Where(d => d.IsRevoked)
                .Select(d => d.Id)
                .ToHashSet();

            var localPinned = await _trustedDevices.ListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var pinned in localPinned)
            {
                if (revokedIds.Contains(pinned.DeviceId))
                {
                    await _trustedDevices.DeleteByDeviceIdAsync(pinned.DeviceId, cancellationToken).ConfigureAwait(false);
                }
            }

            remoteKeys = await _sync
                .GetFamilySnapshotKeysAsync(baseUrl, desktopToken, cancellationToken)
                .ConfigureAwait(false);

            // Parent Mode pairing approves the phone that actually claimed the pairing code. The
            // phone's key upload may still be in flight, so pairing completion retries this after a
            // short grace period. Unauthenticated background polling NEVER auto-pins (#204).
            if (allowParentAuthorizedInitialBootstrap)
            {
                var remainingPinned = await _trustedDevices.ListAsync(cancellationToken).ConfigureAwait(false);
                var hasApprovedPin = remainingPinned.Any(d => d.IsActive && d.ApprovedByParentAtUtc is not null);
                var activeMobileIds = remoteDevices
                    .Where(d => !d.IsRevoked && !string.Equals(d.Kind, "desktop", StringComparison.OrdinalIgnoreCase))
                    .Select(d => d.Id)
                    .ToHashSet();

                var eligibleBootstrapKeys = remoteKeys
                    .Where(k => !revokedIds.Contains(k.DeviceId)
                        && (activeMobileIds.Count == 0 || activeMobileIds.Contains(k.DeviceId)))
                    .ToList();

                CloudRemoteSnapshotKey? targetKey = null;
                if (newlyPairedMobileDeviceId is { } pairedDeviceId)
                {
                    targetKey = eligibleBootstrapKeys.FirstOrDefault(k => k.DeviceId == pairedDeviceId);
                }
                else if (!hasApprovedPin && eligibleBootstrapKeys.Count == 1)
                {
                    targetKey = eligibleBootstrapKeys[0];
                }

                if (targetKey is not null
                    && TryValidateAndComputeFingerprint(targetKey.PublicKeyBase64, out var fingerprint))
                {
                    var existing = await _trustedDevices
                        .GetByDeviceIdAsync(targetKey.DeviceId, cancellationToken)
                        .ConfigureAwait(false);

                    if (existing is null)
                    {
                        var pinned = CloudTrustedDevice.PinNew(
                            targetKey.DeviceId,
                            targetKey.DisplayName,
                            targetKey.Platform,
                            targetKey.PublicKeyBase64,
                            fingerprint,
                            nowUtc,
                            approvedByParent: true);
                        await _trustedDevices.UpsertAsync(pinned, cancellationToken).ConfigureAwait(false);
                        await WriteAuditAsync(
                                AuditActor.Parent,
                                AuditEventType.SnapshotRecipientKeyPinned,
                                "Auto-approved the X25519 snapshot key of the phone paired in Parent Mode.",
                                nowUtc,
                                new
                                {
                                    deviceId = targetKey.DeviceId,
                                    displayName = pinned.DisplayName,
                                    shortFingerprint = ShortFingerprint(fingerprint),
                                    autoApproved = true,
                                },
                                cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else if (existing.ApprovedByParentAtUtc is null
                        || !existing.IsActive
                        || !string.Equals(
                            existing.SnapshotPublicKeyBase64,
                            targetKey.PublicKeyBase64,
                            StringComparison.Ordinal))
                    {
                        var approved = existing.ApproveRotatedKey(
                            targetKey.PublicKeyBase64,
                            fingerprint,
                            targetKey.DisplayName,
                            nowUtc);
                        await _trustedDevices.UpsertAsync(approved, cancellationToken).ConfigureAwait(false);
                        await WriteAuditAsync(
                                AuditActor.Parent,
                                AuditEventType.SnapshotRecipientKeyPinned,
                                "Auto-approved the rotated X25519 snapshot key of the phone paired in Parent Mode.",
                                nowUtc,
                                new
                                {
                                    deviceId = targetKey.DeviceId,
                                    displayName = approved.DisplayName,
                                    shortFingerprint = ShortFingerprint(fingerprint),
                                    autoApproved = true,
                                    rotatedKey = true,
                                },
                                cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not reconcile family snapshot public keys ({ex.GetType().Name}).");
        }

        return await LoadTrustedDeviceDtosAsync(remoteKeys, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<TrustedSnapshotDeviceDto>> LoadTrustedDeviceDtosAsync(
        IReadOnlyList<CloudRemoteSnapshotKey>? remoteKeys,
        CancellationToken cancellationToken)
    {
        if (_trustedDevices is null)
            return [];

        var local = await _trustedDevices.ListAsync(cancellationToken).ConfigureAwait(false);
        var remoteByDevice = remoteKeys?.ToDictionary(k => k.DeviceId)
            ?? new Dictionary<Guid, CloudRemoteSnapshotKey>();

        if (local.Count == 0 && remoteByDevice.Count == 0)
            return [];

        var list = new List<TrustedSnapshotDeviceDto>(local.Count + remoteByDevice.Count);
        var seenDeviceIds = new HashSet<Guid>();

        foreach (var item in local.Where(d => d.IsActive))
        {
            seenDeviceIds.Add(item.DeviceId);
            var hasConflict = item.ApprovedByParentAtUtc is null;
            if (remoteByDevice.TryGetValue(item.DeviceId, out var remote)
                && TryValidateAndComputeFingerprint(remote.PublicKeyBase64, out var remoteFp))
            {
                if (!string.Equals(remoteFp, item.KeyFingerprintSha256, StringComparison.OrdinalIgnoreCase))
                {
                    hasConflict = true;
                }
            }

            list.Add(new TrustedSnapshotDeviceDto(
                item.DeviceId,
                item.DisplayName,
                item.Platform,
                ShortFingerprint(item.KeyFingerprintSha256),
                item.PinnedAtUtc,
                hasConflict));
        }

        // Surface any newly paired secondary mobile device that is awaiting explicit Parent Mode PIN approval.
        foreach (var remote in remoteByDevice.Values)
        {
            if (seenDeviceIds.Contains(remote.DeviceId))
                continue;

            if (!TryValidateAndComputeFingerprint(remote.PublicKeyBase64, out var remoteFp))
                continue;

            list.Add(new TrustedSnapshotDeviceDto(
                remote.DeviceId,
                remote.DisplayName,
                remote.Platform,
                ShortFingerprint(remoteFp),
                remote.UpdatedAtUtc,
                HasRemoteKeyConflict: true));
        }

        return list;
    }

    private static bool TryValidateAndComputeFingerprint(string? publicKeyBase64, out string fingerprintHex)
    {
        fingerprintHex = string.Empty;
        if (string.IsNullOrWhiteSpace(publicKeyBase64))
            return false;

        var trimmed = publicKeyBase64.Trim();
        if (trimmed.Length > CloudTrustedDevice.MaxPublicKeyBase64Length)
            return false;

        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(trimmed);
        }
        catch (FormatException)
        {
            return false;
        }

        if (!CloudTrustedDevice.IsValidX25519PublicKey(raw))
            return false;

        fingerprintHex = Convert.ToHexString(SHA256.HashData(raw));
        return true;
    }

    private static string ShortFingerprint(string fingerprintHex) =>
        fingerprintHex.Length >= 12 ? fingerprintHex[..12].ToUpperInvariant() : fingerprintHex.ToUpperInvariant();

    private Task WriteAuditAsync(
        AuditActor actor,
        AuditEventType eventType,
        string description,
        DateTime occurredAtUtc,
        object? metadata,
        CancellationToken cancellationToken)
    {
        var metadataJson = metadata is null ? null : JsonSerializer.Serialize(metadata);

        return _auditLogs.AddAsync(
            AuditLog.Record(
                actor,
                eventType,
                description,
                occurredAtUtc,
                metadataJson,
                _correlation.Current),
            cancellationToken);
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private DateTime UtcNow(CloudLink link)
    {
        var now = UtcNow();
        return now < link.UpdatedAtUtc ? link.UpdatedAtUtc : now;
    }

    private sealed record RemoteSnapshot(
        IReadOnlyList<CloudLinkedDevice> Devices,
        int PendingSyncEvents,
        IReadOnlyList<TrustedSnapshotDeviceDto>? TrustedSnapshotDevices = null)
    {
        public static readonly RemoteSnapshot Empty = new([], 0, []);
    }
}
