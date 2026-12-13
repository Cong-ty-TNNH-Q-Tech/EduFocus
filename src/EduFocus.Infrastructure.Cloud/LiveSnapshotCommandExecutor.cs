using System.Security.Cryptography;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.Infrastructure.Cloud;

public interface ILiveSnapshotCommandExecutor
{
    Task<CloudRemoteCommandResult> ExecuteAsync(
        CloudLink link,
        Uri baseUrl,
        CloudRemoteCommand command,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Executes opt-in remote <c>capture_snapshot</c> commands strictly in RAM
/// (<c>ADR-24 §3</c>, <c>INV-SNAP-01</c>). Enforces all four mandatory gates
/// before touching screen or camera buffers:
/// <list type="number">
///   <item>Protection must currently be ON (<c>protection_inactive</c> otherwise).</item>
///   <item>Valid local Ed25519 lease with <c>live_snapshot</c> entitlement.</item>
///   <item>Matching local Parent-PIN consent (<c>Screen</c> and/or <c>Webcam</c>).</item>
///   <item>Locally pinned X25519 public key for the requesting parent device (anti-MITM).</item>
/// </list>
/// Raw JPEG buffers are encrypted with ephemeral X25519 + HKDF-SHA256 + AES-256-GCM,
/// zeroed via <see cref="CryptographicOperations.ZeroMemory"/>, uploaded as opaque
/// ciphertext, audited locally, and surfaced immediately to the student UI.
/// </summary>
public sealed class LiveSnapshotCommandExecutor : ILiveSnapshotCommandExecutor
{
    private readonly IProtectionUseCase _protection;
    private readonly ILicenseEntitlementUseCase _licensing;
    private readonly ICloudTrustedDeviceRepository _trustedDevices;
    private readonly ICloudSyncPort _sync;
    private readonly IScreenSnapshotPort _screenCapturer;
    private readonly ICameraSessionUseCase _cameraSession;
    private readonly ICameraSnapshotEncoderPort _cameraEncoder;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Action<StudentSnapshotNotice>? _onStudentSnapshotCaptured;

    public LiveSnapshotCommandExecutor(
        IProtectionUseCase protection,
        ILicenseEntitlementUseCase licensing,
        ICloudTrustedDeviceRepository trustedDevices,
        ICloudSyncPort sync,
        IScreenSnapshotPort screenCapturer,
        ICameraSessionUseCase cameraSession,
        ICameraSnapshotEncoderPort cameraEncoder,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        Action<StudentSnapshotNotice>? onStudentSnapshotCaptured = null)
    {
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _licensing = licensing ?? throw new ArgumentNullException(nameof(licensing));
        _trustedDevices = trustedDevices ?? throw new ArgumentNullException(nameof(trustedDevices));
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _screenCapturer = screenCapturer ?? throw new ArgumentNullException(nameof(screenCapturer));
        _cameraSession = cameraSession ?? throw new ArgumentNullException(nameof(cameraSession));
        _cameraEncoder = cameraEncoder ?? throw new ArgumentNullException(nameof(cameraEncoder));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _onStudentSnapshotCaptured = onStudentSnapshotCaptured;
    }

    public async Task<CloudRemoteCommandResult> ExecuteAsync(
        CloudLink link,
        Uri baseUrl,
        CloudRemoteCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(command);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        if (!link.IsLinked
            || link.FamilyId is not { } familyId
            || link.DesktopDeviceId is not { } desktopDeviceId
            || string.IsNullOrEmpty(link.DesktopToken))
        {
            return new CloudRemoteCommandResult(CloudRemoteCommandOutcome.Failed, "unlinked");
        }

        // Gate 1: Active study protection ONLY (zero surveillance outside study hours).
        var protectionStatus = await _protection.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        if (!protectionStatus.IsEnabled)
        {
            await WriteRejectionAuditAsync(
                    command,
                    SnapshotCommandResultCodes.ProtectionInactive,
                    "Rejected remote snapshot because desktop study protection is OFF.",
                    nowUtc,
                    cancellationToken)
                .ConfigureAwait(false);
            return new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                SnapshotCommandResultCodes.ProtectionInactive,
                "Chỉ có thể xem nhanh khi chế độ Bảo vệ học tập đang BẬT.");
        }

        // Gate 2: Verified local Ed25519 license entitlement.
        var hasLicense = await _licensing
            .HasEntitlementAsync(DesktopEntitlementCodes.LiveSnapshot, cancellationToken)
            .ConfigureAwait(false);
        if (!hasLicense)
        {
            await WriteRejectionAuditAsync(
                    command,
                    SnapshotCommandResultCodes.LicenseRequired,
                    "Rejected remote snapshot because local Ed25519 license lacks live_snapshot entitlement.",
                    nowUtc,
                    cancellationToken)
                .ConfigureAwait(false);
            return new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                SnapshotCommandResultCodes.LicenseRequired,
                "Tính năng Xem nhanh yêu cầu Gói Gia đình hoặc Mã Tập thể Nhà trường.");
        }

        // Gate 3: Independent local Parent-PIN consent for Screen & Webcam.
        var requestedMode = command.SnapshotMode ?? DesktopSnapshotMode.Both;
        var wantScreen = requestedMode is DesktopSnapshotMode.Screen or DesktopSnapshotMode.Both;
        var wantWebcam = requestedMode is DesktopSnapshotMode.Webcam or DesktopSnapshotMode.Both;

        var allowScreen = wantScreen && link.HasScreenSnapshotConsent;
        var allowWebcam = wantWebcam && link.HasWebcamSnapshotConsent;

        if (!allowScreen && !allowWebcam)
        {
            await WriteRejectionAuditAsync(
                    command,
                    SnapshotCommandResultCodes.ConsentNotGranted,
                    "Rejected remote snapshot because local Parent Mode snapshot consent is disabled.",
                    nowUtc,
                    cancellationToken)
                .ConfigureAwait(false);
            return new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                SnapshotCommandResultCodes.ConsentNotGranted,
                "Phụ huynh chưa bật quyền xem nhanh màn hình/webcam trong Parent Mode trên máy tính.");
        }

        // Gate 4: Locally Parent-PIN-approved X25519 public key verification (prevents relay MITM & rogue device injection).
        var remoteKeys = await _sync
            .GetFamilySnapshotKeysAsync(baseUrl, link.DesktopToken, cancellationToken)
            .ConfigureAwait(false);

        // Immediately purge locally pinned keys for any mobile device that was revoked on the server.
        var activeRemoteDeviceIds = remoteKeys.Select(k => k.DeviceId).ToHashSet();
        var allLocalPinned = await _trustedDevices.ListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var stalePinned in allLocalPinned)
        {
            if (!activeRemoteDeviceIds.Contains(stalePinned.DeviceId))
            {
                await _trustedDevices.DeleteByDeviceIdAsync(stalePinned.DeviceId, cancellationToken).ConfigureAwait(false);
            }
        }

        var remoteKey = remoteKeys.FirstOrDefault(k => k.DeviceId == command.RequestedByDeviceId);
        if (remoteKey is null
            || !SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(remoteKey.PublicKeyBase64, out var recipientPublicKey))
        {
            await WriteRejectionAuditAsync(
                    command,
                    SnapshotCommandResultCodes.UntrustedRecipientKey,
                    "Rejected remote snapshot because the requesting device has no valid X25519 public key.",
                    nowUtc,
                    cancellationToken)
                .ConfigureAwait(false);
            return new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                SnapshotCommandResultCodes.UntrustedRecipientKey,
                "Thiết bị điện thoại yêu cầu chưa đăng ký khóa mã hóa đầu-cuối hợp lệ.");
        }

        byte[]? screenJpeg = null;
        byte[]? webcamJpeg = null;

        try
        {
            var computedFingerprint = SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(recipientPublicKey);
            var pinned = await _trustedDevices
                .GetByDeviceIdAsync(command.RequestedByDeviceId, cancellationToken)
                .ConfigureAwait(false);

            if (pinned is null
                || !pinned.IsActive
                || pinned.ApprovedByParentAtUtc is null
                || !string.Equals(pinned.KeyFingerprintSha256, computedFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                await WriteAuditAsync(
                        AuditEventType.RemoteSnapshotRejected,
                        pinned is null || pinned.ApprovedByParentAtUtc is null
                            ? "Rejected remote snapshot because requesting device X25519 key has not been approved by Parent PIN locally."
                            : "Rejected remote snapshot because server X25519 public key differed from locally pinned key.",
                        nowUtc,
                        new
                        {
                            commandId = command.Id,
                            deviceId = command.RequestedByDeviceId,
                            reason = SnapshotCommandResultCodes.UntrustedRecipientKey,
                            expectedFingerprint = pinned is null ? "unpinned" : ShortFp(pinned.KeyFingerprintSha256),
                            actualFingerprint = ShortFp(computedFingerprint),
                        },
                        cancellationToken)
                    .ConfigureAwait(false);

                return new CloudRemoteCommandResult(
                    CloudRemoteCommandOutcome.Failed,
                    SnapshotCommandResultCodes.UntrustedRecipientKey,
                    "Khóa mã hóa X25519 của điện thoại chưa được phê duyệt hoặc đã thay đổi. Vui lòng mở Parent Mode trên máy tính để xác nhận bằng mã PIN.");
            }

            var recipientDisplayName = pinned.DisplayName;

            // Capture Screen in RAM (if requested and consented)
            string screenStatus;
            int? screenWidth = null;
            int? screenHeight = null;
            if (!wantScreen)
            {
                screenStatus = SnapshotPartStatuses.NotRequested;
            }
            else if (!allowScreen)
            {
                screenStatus = SnapshotPartStatuses.DisabledByConsent;
            }
            else
            {
                var screenCapture = await _screenCapturer.CaptureScreenJpegAsync(cancellationToken).ConfigureAwait(false);
                screenStatus = screenCapture.Status;
                screenJpeg = screenCapture.JpegBytes;
                screenWidth = screenCapture.Width;
                screenHeight = screenCapture.Height;
            }

            // Capture Webcam in RAM (if requested and consented, without disrupting Zoom/Meet)
            string webcamStatus;
            int? webcamWidth = null;
            int? webcamHeight = null;
            if (!wantWebcam)
            {
                webcamStatus = SnapshotPartStatuses.NotRequested;
            }
            else if (!allowWebcam)
            {
                webcamStatus = SnapshotPartStatuses.DisabledByConsent;
            }
            else
            {
                var camCapture = await _cameraSession
                    .CaptureSingleSnapshotAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (camCapture.Captured && camCapture.Frame is not null)
                {
                    using (camCapture.Frame)
                    {
                        var encoded = _cameraEncoder.EncodeFrameToJpeg(camCapture.Frame);
                        webcamStatus = encoded.Status;
                        webcamJpeg = encoded.JpegBytes;
                        webcamWidth = encoded.Width;
                        webcamHeight = encoded.Height;
                    }
                }
                else
                {
                    webcamStatus = camCapture.Failure switch
                    {
                        CameraFailureKind.Busy => SnapshotPartStatuses.CameraBusyOnlineClass,
                        CameraFailureKind.NotFound => SnapshotPartStatuses.NoCameraHardware,
                        _ => SnapshotPartStatuses.CaptureFailed,
                    };
                }
            }

            var hasScreenImage = screenJpeg is { Length: > 0 };
            var hasWebcamImage = webcamJpeg is { Length: > 0 };

            if (!hasScreenImage && !hasWebcamImage)
            {
                var failureCode = ResolvePrimaryFailureCode(wantScreen, allowScreen, screenStatus, wantWebcam, allowWebcam, webcamStatus);
                await WriteRejectionAuditAsync(
                        command,
                        failureCode,
                        $"Remote snapshot produced no image ({screenStatus}/{webcamStatus}).",
                        nowUtc,
                        cancellationToken)
                    .ConfigureAwait(false);
                return new CloudRemoteCommandResult(
                    CloudRemoteCommandOutcome.Failed,
                    failureCode,
                    DescribeFailureMessageVi(failureCode));
            }

            var capturedAtOffset = new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
            byte[] envelope;
            try
            {
                envelope = SnapshotEnvelopeCrypto.EncryptManifest(
                    command.Id,
                    capturedAtOffset,
                    MapCaptureMode(requestedMode),
                    screenStatus,
                    hasScreenImage ? screenJpeg.AsSpan() : ReadOnlySpan<byte>.Empty,
                    screenWidth,
                    screenHeight,
                    webcamStatus,
                    hasWebcamImage ? webcamJpeg.AsSpan() : ReadOnlySpan<byte>.Empty,
                    webcamWidth,
                    webcamHeight,
                    recipientPublicKey,
                    familyId,
                    desktopDeviceId,
                    command.RequestedByDeviceId,
                    command.ExpiresAtUtc.ToUnixTimeSeconds());

                await _sync
                    .UploadEncryptedSnapshotAsync(baseUrl, link.DesktopToken, command.Id, envelope, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Screen and/or webcam hardware has ALREADY been activated (e.g. webcam LED blinked).
                // Always notify the student and write a local AuditLog before returning/propagating (#233).
                NotifyStudentBestEffort(new StudentSnapshotNotice(
                    command.Id,
                    nowUtc,
                    requestedMode,
                    hasScreenImage,
                    hasWebcamImage,
                    recipientDisplayName));

                await WriteAuditAsync(
                        AuditEventType.RemoteSnapshotRejected,
                        "Activated local snapshot sensor(s) in RAM, zeroed buffers, and aborted because E2EE packaging or upload failed.",
                        nowUtc,
                        new
                        {
                            commandId = command.Id,
                            requestedByDeviceId = command.RequestedByDeviceId,
                            requestedByName = recipientDisplayName,
                            mode = requestedMode.ToString(),
                            screenCaptured = hasScreenImage,
                            webcamCaptured = hasWebcamImage,
                            reason = SnapshotCommandResultCodes.CaptureFailed,
                            errorType = ex.GetType().Name,
                        },
                        CancellationToken.None)
                    .ConfigureAwait(false);

                if (ex is OperationCanceledException && cancellationToken.IsCancellationRequested)
                    throw;

                _logger.Warning(
                    LogCategories.Cloud,
                    $"E2EE live snapshot packaging or upload failed after capture ({ex.GetType().Name}).");

                return new CloudRemoteCommandResult(
                    CloudRemoteCommandOutcome.Failed,
                    SnapshotCommandResultCodes.CaptureFailed,
                    "Không thể mã hóa hoặc tải ảnh xem nhanh lên máy chủ.");
            }

            await WriteAuditAsync(
                    AuditEventType.RemoteSnapshotCaptured,
                    "Captured and E2EE-uploaded an ephemeral live snapshot to the paired parent phone.",
                    nowUtc,
                    new
                    {
                        commandId = command.Id,
                        requestedByDeviceId = command.RequestedByDeviceId,
                        requestedByName = recipientDisplayName,
                        mode = requestedMode.ToString(),
                        screenStatus,
                        webcamStatus,
                        envelopeBytes = envelope.Length,
                    },
                    cancellationToken)
                .ConfigureAwait(false);

            var notice = new StudentSnapshotNotice(
                command.Id,
                nowUtc,
                requestedMode,
                hasScreenImage,
                hasWebcamImage,
                recipientDisplayName);
            NotifyStudentBestEffort(notice);

            return new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Succeeded,
                SnapshotCommandResultCodes.Ok);
        }
        finally
        {
            if (screenJpeg is not null)
                CryptographicOperations.ZeroMemory(screenJpeg);
            if (webcamJpeg is not null)
                CryptographicOperations.ZeroMemory(webcamJpeg);
            if (recipientPublicKey.Length > 0)
                CryptographicOperations.ZeroMemory(recipientPublicKey);
        }
    }

    private void NotifyStudentBestEffort(StudentSnapshotNotice notice)
    {
        if (_onStudentSnapshotCaptured is null)
            return;

        try
        {
            _onStudentSnapshotCaptured(notice);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.UI,
                $"Could not deliver student snapshot transparency notice ({ex.GetType().Name}).");
        }
    }

    private static SnapshotCaptureMode MapCaptureMode(DesktopSnapshotMode mode) => mode switch
    {
        DesktopSnapshotMode.Screen => SnapshotCaptureMode.Screen,
        DesktopSnapshotMode.Webcam => SnapshotCaptureMode.Webcam,
        _ => SnapshotCaptureMode.Both,
    };

    private static string ResolvePrimaryFailureCode(
        bool wantScreen,
        bool allowScreen,
        string screenStatus,
        bool wantWebcam,
        bool allowWebcam,
        string webcamStatus)
    {
        if (wantWebcam && allowWebcam && webcamStatus is SnapshotPartStatuses.CameraBusyOnlineClass or SnapshotPartStatuses.NoCameraHardware)
        {
            if (!wantScreen || !allowScreen)
                return webcamStatus;
        }

        if (wantScreen && allowScreen && screenStatus == SnapshotPartStatuses.DesktopLocked)
            return SnapshotCommandResultCodes.DesktopLocked;

        if (wantWebcam && allowWebcam && webcamStatus == SnapshotPartStatuses.CameraBusyOnlineClass)
            return SnapshotPartStatuses.CameraBusyOnlineClass;

        return SnapshotCommandResultCodes.CaptureFailed;
    }

    private static string DescribeFailureMessageVi(string code) => code switch
    {
        SnapshotPartStatuses.CameraBusyOnlineClass =>
            "Webcam đang được sử dụng bởi ứng dụng học trực tuyến (Zoom/Google Meet/Teams).",
        SnapshotPartStatuses.NoCameraHardware =>
            "Không tìm thấy thiết bị webcam trên máy tính học sinh.",
        SnapshotCommandResultCodes.DesktopLocked =>
            "Màn hình máy tính đang ở chế độ khóa của Windows.",
        _ => "Không thể chụp ảnh nhanh vào lúc này.",
    };

    private static string ShortFp(string fp) =>
        fp.Length >= 12 ? fp[..12].ToUpperInvariant() : fp.ToUpperInvariant();

    private Task WriteRejectionAuditAsync(
        CloudRemoteCommand command,
        string reasonCode,
        string description,
        DateTime nowUtc,
        CancellationToken cancellationToken) =>
        WriteAuditAsync(
            AuditEventType.RemoteSnapshotRejected,
            description,
            nowUtc,
            new
            {
                commandId = command.Id,
                requestedByDeviceId = command.RequestedByDeviceId,
                reason = reasonCode,
            },
            cancellationToken);

    private async Task WriteAuditAsync(
        AuditEventType eventType,
        string description,
        DateTime nowUtc,
        object metadata,
        CancellationToken cancellationToken)
    {
        try
        {
            var json = JsonSerializer.Serialize(metadata);
            var record = AuditLog.Record(
                AuditActor.Parent,
                eventType,
                description,
                nowUtc,
                json,
                _correlation.Current);
            await _auditLogs.AddAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not write snapshot audit log ({ex.GetType().Name}).");
        }
    }
}
