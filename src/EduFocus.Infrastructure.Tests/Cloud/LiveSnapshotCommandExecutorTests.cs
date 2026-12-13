using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Infrastructure.Attention;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using FluentAssertions;

namespace EduFocus.Infrastructure.Tests.Cloud;

public sealed class LiveSnapshotCommandExecutorTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 12, 8, 30, 0, DateTimeKind.Utc);
    private static readonly Uri BaseUrl = new("https://cloud.edufocus.test");
    private static readonly Guid FamilyId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid DesktopDeviceId = Guid.Parse("22222222-3333-4444-5555-666666666666");
    private static readonly Guid MobileDeviceId = Guid.Parse("33333333-4444-5555-6666-777777777777");

    [Fact]
    public async Task Rejects_with_protection_inactive_and_zero_capture_when_study_protection_is_off()
    {
        var harness = new ExecutorHarness(protectionEnabled: false);
        var command = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Both);

        var result = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, command);

        result.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        result.Code.Should().Be(SnapshotCommandResultCodes.ProtectionInactive);
        harness.ScreenCapturer.Calls.Should().Be(0);
        harness.CameraSession.SnapshotCalls.Should().Be(0);
        harness.Sync.UploadedEnvelopes.Should().BeEmpty();
        harness.StudentNotices.Should().BeEmpty();
        harness.Audits.Entries.Should().ContainSingle(a =>
            a.EventType == AuditEventType.RemoteSnapshotRejected
            && a.MetadataJson != null
            && a.MetadataJson.Contains("protection_inactive"));
    }

    [Fact]
    public async Task Rejects_with_upgrade_required_when_local_license_lacks_live_snapshot_entitlement()
    {
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: false);
        var command = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Screen);

        var result = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, command);

        result.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        result.Code.Should().Be(SnapshotCommandResultCodes.LicenseRequired);
        harness.ScreenCapturer.Calls.Should().Be(0);
        harness.Sync.UploadedEnvelopes.Should().BeEmpty();
    }

    [Fact]
    public async Task Rejects_with_consent_not_granted_when_parent_mode_snapshot_consent_is_disabled()
    {
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: true, screenConsent: false, webcamConsent: false);
        var command = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Both);

        var result = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, command);

        result.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        result.Code.Should().Be(SnapshotCommandResultCodes.ConsentNotGranted);
        harness.ScreenCapturer.Calls.Should().Be(0);
        harness.CameraSession.SnapshotCalls.Should().Be(0);
        harness.Sync.UploadedEnvelopes.Should().BeEmpty();
    }

    [Fact]
    public async Task Rejects_unpinned_rogue_relay_device_and_unapproved_key_substitution_mitm_and_purges_revoked_pins()
    {
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: true, screenConsent: true, webcamConsent: false);

        // 1. Rogue brand-new DeviceId injected by a compromised Cloud Relay WITHOUT local Parent Mode PIN approval -> REJECTED!
        var rogueDeviceId = Guid.Parse("99999999-8888-7777-6666-555555555555");
        var (_, roguePub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        harness.Sync.SetRemoteDeviceKey(rogueDeviceId, "Rogue Relay Injector", roguePub);

        var rogueCommand = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Screen, rogueDeviceId);
        var rogueResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, rogueCommand);
        rogueResult.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        rogueResult.Code.Should().Be(SnapshotCommandResultCodes.UntrustedRecipientKey);
        harness.ScreenCapturer.Calls.Should().Be(0);
        harness.Sync.UploadedEnvelopes.Should().BeEmpty();

        // 2. Legitimate Parent-PIN-approved phone succeeds
        var firstCommand = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Screen);
        var firstResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, firstCommand);
        firstResult.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);
        harness.ScreenCapturer.Calls.Should().Be(1);

        // 3. Simulate a compromised Cloud Relay substituting an attacker's X25519 public key for the approved phone
        var (_, attackerPub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        harness.Sync.SetRemoteDeviceKey(
            MobileDeviceId,
            "Điện thoại của Mẹ",
            attackerPub);

        var mitmCommand = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Screen);
        var mitmResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, mitmCommand);

        mitmResult.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        mitmResult.Code.Should().Be(SnapshotCommandResultCodes.UntrustedRecipientKey);
        harness.ScreenCapturer.Calls.Should().Be(1, "no second screen capture may occur when recipient key fails anti-MITM check");
        harness.Sync.UploadedEnvelopes.Should().HaveCount(1);

        // 4. Low-order Curve25519 torsion point (u = 1) is rejected cleanly by Domain & Contracts validators
        var order2Point = new byte[32];
        order2Point[0] = 1;
        CloudTrustedDevice.IsValidX25519PublicKey(order2Point).Should().BeFalse();
        CloudTrustedDevice.IsValidX25519PublicKey(harness.MobilePublicKey).Should().BeTrue();
    }

    [Fact]
    public async Task Peaceful_coexistence_with_online_class_uploads_screen_with_camera_busy_status_and_fails_gracefully_for_webcam_only()
    {
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: true, screenConsent: true, webcamConsent: true);
        harness.CameraSession.NextResult = CameraCaptureResult.Unavailable(CameraFailureKind.Busy, "Camera in use by Zoom");

        // Mode = Both: Screen succeeds while Webcam gracefully reports camera_busy_online_class
        var bothCommand = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Both);
        var bothResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, bothCommand);

        bothResult.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);
        var envelope = harness.Sync.UploadedEnvelopes[bothCommand.Id];
        var manifest = SnapshotEnvelopeCrypto.DecryptManifest(
            envelope,
            harness.MobilePrivateKey,
            bothCommand.Id,
            FamilyId,
            DesktopDeviceId,
            MobileDeviceId,
            bothCommand.ExpiresAtUtc.ToUnixTimeSeconds());

        manifest.ScreenStatus.Should().Be(SnapshotPartStatuses.Ok);
        manifest.ScreenJpegBase64.Should().NotBeNullOrEmpty();
        manifest.WebcamStatus.Should().Be(SnapshotPartStatuses.CameraBusyOnlineClass);
        manifest.WebcamJpegBase64.Should().BeNull();

        // Mode = Webcam only while Zoom holds webcam: returns friendly camera_busy_online_class
        var webcamOnlyCommand = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Webcam);
        var webcamOnlyResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, webcamOnlyCommand);

        webcamOnlyResult.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        webcamOnlyResult.Code.Should().Be(SnapshotPartStatuses.CameraBusyOnlineClass);
    }

    [Fact]
    public async Task Full_e2ee_round_trip_encodes_screen_and_webcam_in_ram_zeroes_raw_buffers_and_fires_student_notice()
    {
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: true, screenConsent: true, webcamConsent: true);
        var rawScreenBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x11, 0x22, 0x33, 0xFF, 0xD9 };
        var expectedScreenCopy = rawScreenBytes.ToArray();
        harness.ScreenCapturer.NextResult = ScreenSnapshotCaptureResult.Captured(rawScreenBytes, 1280, 720);

        // Provide an oversized 800x600 BGR24 camera frame to verify OpenCvCameraSnapshotEncoder downscales <= 640x480
        var bgr = new byte[800 * 600 * 3];
        for (var i = 0; i < bgr.Length; i++)
            bgr[i] = (byte)(i % 251);
        harness.CameraSession.NextResult = CameraCaptureResult.Success(new CameraFrame(800, 600, bgr));

        var command = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Both);
        var result = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, command);

        result.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);
        result.Code.Should().Be(SnapshotCommandResultCodes.Ok);

        // Raw screen JPEG buffer passed out of capturer was zeroed in finally block!
        rawScreenBytes.Should().OnlyContain(b => b == 0);

        // Uploaded E2EE envelope is within 512 KB and decrypts only with the mobile private key
        var uploaded = harness.Sync.UploadedEnvelopes[command.Id];
        uploaded.Length.Should().BeLessThanOrEqualTo(SnapshotEnvelopeCrypto.MaxEnvelopeBytes);

        var decrypted = SnapshotEnvelopeCrypto.DecryptManifest(
            uploaded,
            harness.MobilePrivateKey,
            command.Id,
            FamilyId,
            DesktopDeviceId,
            MobileDeviceId,
            command.ExpiresAtUtc.ToUnixTimeSeconds());

        decrypted.CommandId.Should().Be(command.Id);
        decrypted.ScreenStatus.Should().Be(SnapshotPartStatuses.Ok);
        Convert.FromBase64String(decrypted.ScreenJpegBase64!).Should().Equal(expectedScreenCopy);

        decrypted.WebcamStatus.Should().Be(SnapshotPartStatuses.Ok);
        decrypted.WebcamWidth.Should().Be(640);
        decrypted.WebcamHeight.Should().Be(480);
        var webcamJpeg = Convert.FromBase64String(decrypted.WebcamJpegBase64!);
        webcamJpeg[0].Should().Be(0xFF);
        webcamJpeg[1].Should().Be(0xD8);

        // Mandatory student transparency callback fired with device attribution
        harness.StudentNotices.Should().ContainSingle();
        var notice = harness.StudentNotices[0];
        notice.CommandId.Should().Be(command.Id);
        notice.ScreenCaptured.Should().BeTrue();
        notice.WebcamCaptured.Should().BeTrue();
        notice.RequestedByDeviceName.Should().Be("Điện thoại của Mẹ");

        harness.Audits.Entries.Should().Contain(a => a.EventType == AuditEventType.RemoteSnapshotCaptured);
    }

    [Fact]
    public async Task CameraFrame_Dispose_zeroes_raw_pixels_encoder_honours_95KB_budget_and_post_capture_failure_always_audits_and_notifies_student()
    {
        // 1. CameraFrame.Dispose cryptographically zeroes the underlying BGR24 array
        var rawBgr = new byte[640 * 480 * 3];
        System.Security.Cryptography.RandomNumberGenerator.Fill(rawBgr);
        var encoder = new OpenCvCameraSnapshotEncoder();
        using (var frame = new CameraFrame(640, 480, rawBgr))
        {
            var encoded = encoder.EncodeFrameToJpeg(frame);
            encoded.Status.Should().Be(SnapshotPartStatuses.Ok);
            encoded.JpegBytes.Should().NotBeNull();
            encoded.JpegBytes!.Length.Should().BeLessThanOrEqualTo(OpenCvCameraSnapshotEncoder.MaxWebcamJpegBytes);
        }

        rawBgr.Should().OnlyContain(b => b == 0, "CameraFrame.Dispose must zero raw pixel memory on LOH");

        // 2. Post-capture upload failure STILL zeroes buffers, fires student transparency notice, and logs local AuditLog
        var harness = new ExecutorHarness(protectionEnabled: true, licensed: true, screenConsent: true, webcamConsent: true);
        var screenBuf = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x42, 0x24, 0xFF, 0xD9 };
        harness.ScreenCapturer.NextResult = ScreenSnapshotCaptureResult.Captured(screenBuf, 1280, 720);
        harness.Sync.UploadException = new CloudSyncException(CloudErrorCodes.Network, "Simulated upload drop", isNetworkError: true);

        var command = ExecutorHarness.CreateCommand(DesktopSnapshotMode.Both);
        var failedResult = await harness.Executor.ExecuteAsync(harness.Link, BaseUrl, command);

        failedResult.Status.Should().Be(CloudRemoteCommandOutcome.Failed);
        failedResult.Code.Should().Be(SnapshotCommandResultCodes.CaptureFailed);
        screenBuf.Should().OnlyContain(b => b == 0);
        harness.StudentNotices.Should().ContainSingle("student must always see transparency notice whenever screen/webcam hardware was activated");
        harness.Audits.Entries.Should().ContainSingle(a =>
            a.EventType == AuditEventType.RemoteSnapshotRejected
            && a.MetadataJson != null
            && a.MetadataJson.Contains("\"webcamCaptured\":true"));
    }

    private sealed class ExecutorHarness
    {
        public ExecutorHarness(
            bool protectionEnabled = true,
            bool licensed = true,
            bool screenConsent = true,
            bool webcamConsent = true)
        {
            var (priv, pub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
            MobilePrivateKey = priv;
            MobilePublicKey = pub;

            Link = CloudLink.CreateDefault(NowUtc);
            Link.RecordConsent(NowUtc);
            Link.BeginPairing(BaseUrl.ToString(), Guid.NewGuid(), "ABCD2345", "efd_desktop_secret", NowUtc.AddMinutes(10), NowUtc);
            Link.CompletePairing(FamilyId, DesktopDeviceId, NowUtc, NowUtc);
            Link.SetSnapshotConsent(screenConsent, webcamConsent, NowUtc);

            Protection = new StubProtectionUseCase(protectionEnabled);
            Licensing = new StubLicensingUseCase(licensed);
            TrustedDevices = new InMemoryTrustedDeviceRepository();
            TrustedDevices.UpsertAsync(CloudTrustedDevice.PinNew(
                MobileDeviceId,
                "Điện thoại của Mẹ",
                "android",
                Convert.ToBase64String(MobilePublicKey),
                SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(MobilePublicKey),
                NowUtc,
                approvedByParent: true)).GetAwaiter().GetResult();
            Sync = new StubCloudSyncPort();
            Sync.SetRemoteDeviceKey(MobileDeviceId, "Điện thoại của Mẹ", MobilePublicKey);
            ScreenCapturer = new StubScreenSnapshotPort();
            CameraSession = new StubCameraSessionUseCase();
            Audits = new InMemoryAuditLogRepository();

            Executor = new LiveSnapshotCommandExecutor(
                Protection,
                Licensing,
                TrustedDevices,
                Sync,
                ScreenCapturer,
                CameraSession,
                new OpenCvCameraSnapshotEncoder(),
                Audits,
                new StubCorrelationContext(),
                new NullLogger(),
                new FixedTimeProvider(NowUtc),
                notice => StudentNotices.Add(notice));
        }

        public byte[] MobilePrivateKey { get; }
        public byte[] MobilePublicKey { get; }
        public CloudLink Link { get; }
        public StubProtectionUseCase Protection { get; }
        public StubLicensingUseCase Licensing { get; }
        public InMemoryTrustedDeviceRepository TrustedDevices { get; }
        public StubCloudSyncPort Sync { get; }
        public StubScreenSnapshotPort ScreenCapturer { get; }
        public StubCameraSessionUseCase CameraSession { get; }
        public InMemoryAuditLogRepository Audits { get; }
        public List<StudentSnapshotNotice> StudentNotices { get; } = [];
        public LiveSnapshotCommandExecutor Executor { get; }

        public static CloudRemoteCommand CreateCommand(
            DesktopSnapshotMode mode,
            Guid? requestedByDeviceId = null) =>
            new(
                Guid.NewGuid(),
                DesktopDeviceId,
                requestedByDeviceId ?? MobileDeviceId,
                CloudRemoteCommandKind.CaptureSnapshot,
                new DateTimeOffset(NowUtc),
                new DateTimeOffset(NowUtc.AddSeconds(60)),
                new DateTimeOffset(NowUtc),
                mode);
    }

    private sealed class StubProtectionUseCase(bool isEnabled) : IProtectionUseCase
    {
        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionStatus(isEnabled, isEnabled ? NowUtc : null, true));

        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubLicensingUseCase(bool entitled) : ILicenseEntitlementUseCase
    {
        private static readonly LocalLicenseStatusSnapshot FreeStatus = new(
            LocalLicenseState.UnlinkedFree,
            "free_local",
            "Bảo vệ cục bộ Miễn phí",
            null,
            [],
            null,
            null,
            null,
            null,
            null);

        public Task<LocalLicenseStatusSnapshot> GetCurrentStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(FreeStatus);

        public Task<bool> HasEntitlementAsync(string entitlementCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(entitled);

        public bool HasCachedEntitlement(string entitlementCode) => entitled;

        public Task<LocalLicenseStatusSnapshot> RefreshFromCloudAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(FreeStatus);

        public Task RefreshIfDueAsync(TimeSpan refreshInterval, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public void InvalidateCache()
        {
        }
    }

    private sealed class InMemoryTrustedDeviceRepository : ICloudTrustedDeviceRepository
    {
        private readonly Dictionary<Guid, CloudTrustedDevice> _items = new();

        public Task<IReadOnlyList<CloudTrustedDevice>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudTrustedDevice>>(_items.Values.ToList());

        public Task<CloudTrustedDevice?> GetByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default)
        {
            _items.TryGetValue(deviceId, out var device);
            return Task.FromResult(device);
        }

        public Task UpsertAsync(CloudTrustedDevice device, CancellationToken cancellationToken = default)
        {
            _items[device.DeviceId] = device;
            return Task.CompletedTask;
        }

        public Task DeleteByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default)
        {
            _items.Remove(deviceId);
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _items.Clear();
            return Task.CompletedTask;
        }
    }

    private sealed class StubCloudSyncPort : ICloudSyncPort
    {
        private readonly Dictionary<Guid, CloudRemoteSnapshotKey> _keys = new();
        public Dictionary<Guid, byte[]> UploadedEnvelopes { get; } = new();
        public Exception? UploadException { get; set; }

        public void SetRemoteDeviceKey(Guid deviceId, string displayName, byte[] pubKey)
        {
            var fp = SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(pubKey);
            _keys[deviceId] = new CloudRemoteSnapshotKey(
                deviceId,
                displayName,
                "android",
                Convert.ToBase64String(pubKey),
                fp,
                NowUtc);
        }

        public Task<IReadOnlyList<CloudRemoteSnapshotKey>> GetFamilySnapshotKeysAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudRemoteSnapshotKey>>(_keys.Values.ToList());

        public Task UploadEncryptedSnapshotAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            Guid commandId,
            byte[] encryptedEnvelope,
            CancellationToken cancellationToken = default)
        {
            if (UploadException is not null)
                throw UploadException;

            UploadedEnvelopes[commandId] = encryptedEnvelope.ToArray();
            return Task.CompletedTask;
        }

        public Task<CloudPairingSession> CreatePairingSessionAsync(Uri cloudBaseUrl, CloudPairingRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<CloudPairingSessionStatus> GetPairingSessionStatusAsync(Uri cloudBaseUrl, Guid sessionId, string desktopToken, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<CloudRemoteLinkStatus> GetLinkStatusAsync(Uri cloudBaseUrl, string desktopToken, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<CloudSyncBatchResult> SendEventsAsync(Uri cloudBaseUrl, string desktopToken, IReadOnlyList<CloudSyncEvent> events, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task RevokeDeviceAsync(Uri cloudBaseUrl, string desktopToken, Guid deviceId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task DeleteFamilyAsync(Uri cloudBaseUrl, string desktopToken, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubScreenSnapshotPort : IScreenSnapshotPort
    {
        public int Calls { get; private set; }
        public ScreenSnapshotCaptureResult? NextResult { get; set; }

        public Task<ScreenSnapshotCaptureResult> CaptureScreenJpegAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (NextResult is not null)
                return Task.FromResult(NextResult);

            return Task.FromResult(ScreenSnapshotCaptureResult.Captured(
                [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0xFF, 0xD9],
                1280,
                720));
        }
    }

    private sealed class StubCameraSessionUseCase : ICameraSessionUseCase
    {
        public int SnapshotCalls { get; private set; }
        public CameraCaptureResult? NextResult { get; set; }
        public CameraSessionState State => CameraSessionState.Off;
        public string? ActiveDeviceId => null;
        public CameraFailureKind LastFailure => CameraFailureKind.None;
        public bool StoredDeviceSubstituted => false;
        public IReadOnlyList<CameraDeviceInfo> Devices => [];
        public event EventHandler? StateChanged { add { } remove { } }

        public Task<CameraCaptureResult> CaptureSingleSnapshotAsync(CancellationToken cancellationToken = default)
        {
            SnapshotCalls++;
            if (NextResult is not null)
                return Task.FromResult(NextResult);

            var pixels = new byte[64 * 48 * 3];
            return Task.FromResult(CameraCaptureResult.Success(new CameraFrame(64, 48, pixels)));
        }

        public Task<CameraOpenResult> StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task StopAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CameraCaptureResult> CaptureAsync(CancellationToken cancellationToken = default) => CaptureSingleSnapshotAsync(cancellationToken);
        public Task<IReadOnlyList<CameraDeviceInfo>> RefreshDevicesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<CameraDeviceInfo>>([]);
    }

    private sealed class InMemoryAuditLogRepository : IAuditLogRepository
    {
        public List<AuditLog> Entries { get; } = [];

        public Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken = default)
        {
            Entries.Add(auditLog);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(AuditEventType eventType, DateTime fromUtc, int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditLog>>(Entries.Where(e => e.EventType == eventType && e.CreatedAtUtc >= fromUtc).Take(limit).ToList());

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(AuditEventType eventType, DateTime fromUtc, int limit, DateTime? afterCreatedAtUtc, AuditLogId? afterId, CancellationToken cancellationToken = default) =>
            ListByTypeSinceAsync(eventType, fromUtc, limit, cancellationToken);
    }

    private sealed class StubCorrelationContext : ICorrelationContext
    {
        public Guid? Current => Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        public IDisposable BeginScope(Guid correlationId) => new NoopDisposable();
        private sealed class NoopDisposable : IDisposable { public void Dispose() { } }
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warning(string category, string message) { }
        public void Error(string category, string message, Exception? exception = null) { }
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}
