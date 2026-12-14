using System.Security.Cryptography;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Snapshots;

public enum LiveSnapshotOutcomeStatus
{
    Captured,
    CancelledByAuth,
    PaywallRequired,
    ProtectionInactive,
    ConsentNotGranted,
    UntrustedRecipientKey,
    CameraBusyOnlineClass,
    NoCameraHardware,
    DesktopLocked,
    DesktopOfflineOrTimeout,
    RateLimited,
    Failed,
}

/// <summary>
/// Holds decrypted JPEG buffers strictly in RAM for the 120-second ephemeral
/// viewer (<c>ADR-24 §3.4</c>). Calling <see cref="Purge"/> or <see cref="Dispose"/>
/// overwrites every raw byte with zeros via <see cref="CryptographicOperations.ZeroMemory"/>.
/// </summary>
public sealed class DecryptedLiveSnapshotSession : IDisposable
{
    private readonly object _gate = new();
    private byte[]? _screenJpegBytes;
    private byte[]? _webcamJpegBytes;
    private bool _isPurged;

    public DecryptedLiveSnapshotSession(
        Guid commandId,
        DateTimeOffset capturedAtUtc,
        SnapshotCaptureMode captureMode,
        string screenStatus,
        byte[]? screenJpegBytes,
        int? screenWidth,
        int? screenHeight,
        string webcamStatus,
        byte[]? webcamJpegBytes,
        int? webcamWidth,
        int? webcamHeight)
    {
        CommandId = commandId;
        CapturedAtUtc = capturedAtUtc;
        CaptureMode = captureMode;
        ScreenStatus = screenStatus;
        _screenJpegBytes = screenJpegBytes;
        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;
        WebcamStatus = webcamStatus;
        _webcamJpegBytes = webcamJpegBytes;
        WebcamWidth = webcamWidth;
        WebcamHeight = webcamHeight;
    }

    public Guid CommandId { get; }

    public DateTimeOffset CapturedAtUtc { get; }

    public SnapshotCaptureMode CaptureMode { get; }

    public string ScreenStatus { get; }

    public int? ScreenWidth { get; }

    public int? ScreenHeight { get; }

    public string WebcamStatus { get; }

    public int? WebcamWidth { get; }

    public int? WebcamHeight { get; }

    public bool IsPurged
    {
        get
        {
            lock (_gate)
            {
                return _isPurged;
            }
        }
    }

    public byte[]? GetScreenJpegCopyOrNull()
    {
        lock (_gate)
        {
            return _isPurged || _screenJpegBytes is null ? null : _screenJpegBytes.ToArray();
        }
    }

    public byte[]? GetWebcamJpegCopyOrNull()
    {
        lock (_gate)
        {
            return _isPurged || _webcamJpegBytes is null ? null : _webcamJpegBytes.ToArray();
        }
    }

    public void Purge()
    {
        lock (_gate)
        {
            if (_screenJpegBytes is not null)
            {
                CryptographicOperations.ZeroMemory(_screenJpegBytes);
                _screenJpegBytes = null;
            }

            if (_webcamJpegBytes is not null)
            {
                CryptographicOperations.ZeroMemory(_webcamJpegBytes);
                _webcamJpegBytes = null;
            }

            _isPurged = true;
        }
    }

    public void Dispose() => Purge();
}

public sealed record LiveSnapshotCaptureOutcome(
    LiveSnapshotOutcomeStatus Status,
    DecryptedLiveSnapshotSession? Session,
    string MessageVi,
    int? RetryAfterSeconds = null,
    bool SuggestUpgrade = false);

public interface ILiveSnapshotService
{
    bool IsAwaitingSystemAuth => false;

    Task<string> EnsureDeviceSnapshotKeyRegisteredAsync(CancellationToken cancellationToken = default);

    Task<LiveSnapshotCaptureOutcome> RequestAndDecryptSnapshotAsync(
        Guid targetDesktopDeviceId,
        string desktopDisplayName,
        SnapshotCaptureMode mode,
        CancellationToken cancellationToken = default);

    Task<LiveSnapshotCaptureOutcome> RequestAndDecryptSnapshotAsync(
        Guid targetDesktopDeviceId,
        string desktopDisplayName,
        SnapshotCaptureMode mode,
        Func<bool>? isViewerForeground,
        CancellationToken cancellationToken = default) =>
        RequestAndDecryptSnapshotAsync(targetDesktopDeviceId, desktopDisplayName, mode, cancellationToken);
}

public sealed class LiveSnapshotService : ILiveSnapshotService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(1500);
    public static readonly TimeSpan TotalWaitBudget = TimeSpan.FromSeconds(58);
    public const int DefaultCooldownSeconds = 60;

    private readonly ICloudApiClient _api;
    private readonly ISnapshotKeyStore _keyStore;
    private readonly ILiveSnapshotAuthService _auth;
    private readonly SubscriptionStateStore _subscriptionStore;
    private readonly AppState _appState;
    private readonly SessionExpiryService _sessionExpiry;
    private readonly PushEventHub? _pushEvents;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    private string? _registeredKeyIdentity;
    private int _awaitingAuthCount;

    public bool IsAwaitingSystemAuth => Volatile.Read(ref _awaitingAuthCount) > 0;

    public LiveSnapshotService(
        ICloudApiClient api,
        ISnapshotKeyStore keyStore,
        ILiveSnapshotAuthService auth,
        SubscriptionStateStore subscriptionStore,
        AppState appState,
        SessionExpiryService sessionExpiry,
        PushEventHub? pushEvents = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _subscriptionStore = subscriptionStore ?? throw new ArgumentNullException(nameof(subscriptionStore));
        _appState = appState ?? throw new ArgumentNullException(nameof(appState));
        _sessionExpiry = sessionExpiry ?? throw new ArgumentNullException(nameof(sessionExpiry));
        _pushEvents = pushEvents;
        _delay = delay ?? Task.Delay;
    }

    public async Task<string> EnsureDeviceSnapshotKeyRegisteredAsync(CancellationToken cancellationToken = default)
    {
        var pubBase64 = await _keyStore.EnsurePublicKeyBase64Async(cancellationToken).ConfigureAwait(false);
        if (!_appState.IsLinked || _appState.FamilyId is not { } familyId || _appState.DeviceId is not { } deviceId)
            return await _keyStore.GetShortFingerprintAsync(cancellationToken).ConfigureAwait(false);

        var identity = $"{familyId:D}:{deviceId:D}:{pubBase64}";
        if (!string.Equals(_registeredKeyIdentity, identity, StringComparison.Ordinal))
        {
            await _api
                .RegisterSnapshotKeyAsync(new RegisterSnapshotKeyRequest(pubBase64), cancellationToken)
                .ConfigureAwait(false);
            _registeredKeyIdentity = identity;
        }

        return await _keyStore.GetShortFingerprintAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<LiveSnapshotCaptureOutcome> RequestAndDecryptSnapshotAsync(
        Guid targetDesktopDeviceId,
        string desktopDisplayName,
        SnapshotCaptureMode mode,
        CancellationToken cancellationToken = default) =>
        RequestAndDecryptSnapshotAsync(
            targetDesktopDeviceId,
            desktopDisplayName,
            mode,
            isViewerForeground: null,
            cancellationToken);

    public async Task<LiveSnapshotCaptureOutcome> RequestAndDecryptSnapshotAsync(
        Guid targetDesktopDeviceId,
        string desktopDisplayName,
        SnapshotCaptureMode mode,
        Func<bool>? isViewerForeground,
        CancellationToken cancellationToken = default)
    {
        if (!_appState.IsLinked
            || _appState.FamilyId is not { } familyId
            || _appState.DeviceId is not { } mobileDeviceId
            || targetDesktopDeviceId == Guid.Empty)
        {
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.Failed,
                null,
                "Chưa có máy tính học sinh được ghép nối hợp lệ.");
        }

        // Pre-flight subscription entitlement check before prompting biometrics.
        if (_subscriptionStore.CurrentStatus is not null
            && !_subscriptionStore.HasEntitlement(EntitlementCodes.LiveSnapshot))
        {
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.PaywallRequired,
                null,
                "Tính năng Xem nhanh màn hình & webcam yêu cầu Gói Gia đình hoặc Mã Tập thể Nhà trường.");
        }

        var cleanDesktopName = string.IsNullOrWhiteSpace(desktopDisplayName)
            ? "Máy tính học sinh"
            : desktopDisplayName.Trim();

        // Mandatory biometric / device-credential prompt on EVERY capture request.
        bool authorized;
        Interlocked.Increment(ref _awaitingAuthCount);
        try
        {
            authorized = await _auth
                .AuthorizeSnapshotAsync(cleanDesktopName, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _awaitingAuthCount);
        }

        if (!authorized)
        {
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.CancelledByAuth,
                null,
                "Đã hủy yêu cầu xem nhanh (chưa xác thực sinh trắc học hoặc mã khóa thiết bị).");
        }

        // Re-check viewer foreground state immediately after system biometric/PIN sheet closes:
        // if the parent locked the screen or switched apps during authentication, abort BEFORE
        // sending POST /v1/commands (preventing silent background capture, student toast, and quota burn).
        cancellationToken.ThrowIfCancellationRequested();
        if (isViewerForeground is not null && !isViewerForeground())
        {
            throw new ViewerLeftForegroundException("Snapshot viewer left foreground during system authentication.");
        }

        using var pushListener = _pushEvents is not null
            ? new CommandPushWaiter(_pushEvents)
            : null;

        try
        {
            await EnsureDeviceSnapshotKeyRegisteredAsync(cancellationToken).ConfigureAwait(false);

            var command = await _api
                .CreateCommandAsync(
                    new CreateCommandRequest(
                        RemoteCommandKind.CaptureSnapshot,
                        targetDesktopDeviceId,
                        ReplacePending: true,
                        SnapshotMode: mode),
                    cancellationToken)
                .ConfigureAwait(false);

            pushListener?.BindCommand(command.Id);
            command = await WaitForCommandCompletionAsync(command, pushListener, cancellationToken).ConfigureAwait(false);

            if (command.Status == RemoteCommandStatus.Succeeded)
            {
                // Re-check viewer foreground state strictly BEFORE GET /v1/snapshots/{id}/blob
                // so a backgrounded app never burns the one-time E2EE ciphertext unseen.
                cancellationToken.ThrowIfCancellationRequested();
                if (isViewerForeground is not null && !isViewerForeground())
                {
                    throw new ViewerLeftForegroundException("Snapshot viewer left foreground before burn-on-read download.");
                }

                return await DownloadAndDecryptAsync(
                        command,
                        familyId,
                        targetDesktopDeviceId,
                        mobileDeviceId,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return MapNonSucceededCommand(command);
        }
        catch (ViewerLeftForegroundException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
            {
                await _sessionExpiry.HandleUnauthorizedAsync(ex, cancellationToken).ConfigureAwait(false);
                return new LiveSnapshotCaptureOutcome(
                    LiveSnapshotOutcomeStatus.Failed,
                    null,
                    CloudErrors.SessionExpired);
            }

            if (ex is CloudApiException { StatusCode: 402 } or CloudApiException { Code: "upgrade_required_live_snapshot" })
            {
                return new LiveSnapshotCaptureOutcome(
                    LiveSnapshotOutcomeStatus.PaywallRequired,
                    null,
                    "Tính năng Xem nhanh yêu cầu Gói Gia đình hoặc Mã Tập thể Nhà trường.",
                    SuggestUpgrade: true);
            }

            if (ex is CloudApiException { StatusCode: 429 } rateLimited)
            {
                var retrySecs = Math.Clamp(
                    (int)Math.Ceiling((rateLimited.RetryAfter ?? TimeSpan.FromSeconds(DefaultCooldownSeconds)).TotalSeconds),
                    1,
                    86400);
                var isTrialCap = rateLimited.Code is "trial_snapshot_limit_reached" or "trial_snapshot_daily_cap";
                var rateMsg = rateLimited.Code switch
                {
                    "trial_snapshot_limit_reached" or "trial_snapshot_daily_cap" =>
                        "Gói dùng thử giới hạn tối đa 30 lượt xem nhanh mỗi ngày. Nâng cấp Gói Gia đình để mở hạn mức 6 lượt/giờ.",
                    "rate_limited" or "snapshot_hourly_cap" =>
                        "Gia đình đã đạt giới hạn tối đa 6 lượt xem nhanh trong 1 giờ để tôn trọng không gian học tập. Vui lòng thử lại sau.",
                    _ =>
                        $"Vui lòng chờ {retrySecs} giây giữa hai lần yêu cầu xem nhanh.",
                };
                return new LiveSnapshotCaptureOutcome(
                    LiveSnapshotOutcomeStatus.RateLimited,
                    null,
                    rateMsg,
                    retrySecs,
                    SuggestUpgrade: isTrialCap);
            }

            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.Failed,
                null,
                CloudErrors.Describe(ex));
        }
    }

    private async Task<CommandDto> WaitForCommandCompletionAsync(
        CommandDto initial,
        CommandPushWaiter? pushListener,
        CancellationToken cancellationToken)
    {
        if (IsTerminal(initial.Status))
            return initial;

        var current = initial;
        var started = DateTimeOffset.UtcNow;
        var maxPolls = Math.Max(1, (int)Math.Ceiling(TotalWaitBudget.TotalMilliseconds / PollInterval.TotalMilliseconds));

        for (var attempt = 0; attempt < maxPolls && !IsTerminal(current.Status); attempt++)
        {
            if (DateTimeOffset.UtcNow - started >= TotalWaitBudget)
                break;

            if (pushListener is not null)
            {
                var signalTask = pushListener.WaitNextSignalAsync();
                if (!signalTask.IsCompleted)
                {
                    using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    var delayTask = _delay(PollInterval, delayCts.Token);
                    var completed = await Task.WhenAny(delayTask, signalTask).ConfigureAwait(false);
                    if (completed == signalTask)
                    {
                        await delayCts.CancelAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        await delayTask.ConfigureAwait(false);
                    }
                }
            }
            else
            {
                await _delay(PollInterval, cancellationToken).ConfigureAwait(false);
            }

            current = await _api.GetCommandAsync(current.Id, cancellationToken).ConfigureAwait(false);
        }

        return current;
    }

    private sealed class CommandPushWaiter : IDisposable
    {
        private readonly PushEventHub _hub;
        private readonly object _gate = new();
        private readonly HashSet<Guid> _earlyCommandIds = [];
        private Guid? _boundCommandId;
        private bool _hasPendingSignal;
        private TaskCompletionSource<bool> _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CommandPushWaiter(PushEventHub hub)
        {
            _hub = hub;
            _hub.Received += OnPushReceived;
        }

        public void BindCommand(Guid commandId)
        {
            lock (_gate)
            {
                _boundCommandId = commandId;
                if (_earlyCommandIds.Remove(commandId))
                {
                    _hasPendingSignal = true;
                    _signal.TrySetResult(true);
                }
            }
        }

        public Task WaitNextSignalAsync()
        {
            lock (_gate)
            {
                if (_hasPendingSignal)
                {
                    _hasPendingSignal = false;
                    _signal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    return Task.CompletedTask;
                }

                return _signal.Task;
            }
        }

        private void OnPushReceived(PushNotificationPayload payload)
        {
            if (payload.Type != PushNotificationType.CommandCompleted)
                return;

            lock (_gate)
            {
                if (_boundCommandId is null)
                {
                    if (payload.CommandId is { } earlyId)
                        _earlyCommandIds.Add(earlyId);
                    else
                        _hasPendingSignal = true;
                    return;
                }

                if (payload.CommandId is null || payload.CommandId == _boundCommandId.Value)
                {
                    _hasPendingSignal = true;
                    _signal.TrySetResult(true);
                }
            }
        }

        public void Dispose() => _hub.Received -= OnPushReceived;
    }

    private async Task<LiveSnapshotCaptureOutcome> DownloadAndDecryptAsync(
        CommandDto command,
        Guid familyId,
        Guid desktopDeviceId,
        Guid mobileDeviceId,
        CancellationToken cancellationToken)
    {
        byte[]? envelope = null;
        try
        {
            envelope = await _api
                .DownloadSnapshotCiphertextAsync(command.Id, cancellationToken)
                .ConfigureAwait(false);

            var expiresUnix = command.ExpiresAtUtc.ToUnixTimeSeconds();
            var manifest = await _keyStore
                .WithPrivateKeyAsync(
                    privateKey => SnapshotEnvelopeCrypto.DecryptManifestToBytes(
                        envelope,
                        privateKey.Span,
                        command.Id,
                        familyId,
                        desktopDeviceId,
                        mobileDeviceId,
                        expiresUnix),
                    cancellationToken)
                .ConfigureAwait(false);

            var session = new DecryptedLiveSnapshotSession(
                manifest.CommandId,
                manifest.CapturedAtUtc,
                manifest.CaptureMode,
                manifest.ScreenStatus,
                manifest.ScreenJpegBytes,
                manifest.ScreenWidth,
                manifest.ScreenHeight,
                manifest.WebcamStatus,
                manifest.WebcamJpegBytes,
                manifest.WebcamWidth,
                manifest.WebcamHeight);

            var note = DescribePartialCaptureNote(manifest.ScreenStatus, manifest.WebcamStatus);
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.Captured,
                session,
                note);
        }
        catch (CryptographicException)
        {
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.Failed,
                null,
                "Không giải mã được gói ảnh đầu-cuối (khóa bảo mật không khớp hoặc dữ liệu đã bị thay đổi).");
        }
        finally
        {
            if (envelope is not null)
                CryptographicOperations.ZeroMemory(envelope);
        }
    }

    private static string DescribePartialCaptureNote(string screenStatus, string webcamStatus)
    {
        if (webcamStatus == SnapshotPartStatuses.CameraBusyOnlineClass)
        {
            return "Đã nhận ảnh màn hình. Webcam hiện đang bận bởi ứng dụng học trực tuyến (Zoom/Google Meet/Teams) nên EduFocus không can thiệp.";
        }

        if (webcamStatus == SnapshotPartStatuses.DisabledByConsent)
        {
            return "Đã nhận ảnh màn hình (quyền xem nhanh Webcam đang tắt trong Parent Mode trên máy tính).";
        }

        if (screenStatus == SnapshotPartStatuses.DisabledByConsent)
        {
            return "Đã nhận ảnh webcam (quyền xem nhanh Màn hình đang tắt trong Parent Mode trên máy tính).";
        }

        return "Đã giải mã ảnh đầu-cuối trong bộ nhớ RAM. Bản sao mã hóa trên máy chủ đã tự hủy vĩnh viễn (Burn-on-Read).";
    }

    private static LiveSnapshotCaptureOutcome MapNonSucceededCommand(CommandDto command)
    {
        if (command.Status is RemoteCommandStatus.Pending or RemoteCommandStatus.Delivered or RemoteCommandStatus.Expired)
        {
            return new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.DesktopOfflineOrTimeout,
                null,
                "Máy tính học sinh hiện ngoại tuyến hoặc chưa mở phiên làm việc nên lệnh xem nhanh đã hết hạn sau 60 giây.");
        }

        return command.ResultCode switch
        {
            SnapshotCommandResultCodes.ProtectionInactive => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.ProtectionInactive,
                null,
                "Không thể xem nhanh khi chế độ Bảo vệ học tập trên máy tính đang TẮT (bảo vệ quyền riêng tư ngoài giờ học)."),
            SnapshotCommandResultCodes.ConsentNotGranted => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.ConsentNotGranted,
                null,
                "Quyền Xem nhanh màn hình/webcam đang TẮT trên máy tính. Hãy mở Parent Mode trên máy tính (nhập PIN) để bật."),
            SnapshotCommandResultCodes.UntrustedRecipientKey => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.UntrustedRecipientKey,
                null,
                "Khóa mã hóa X25519 của điện thoại đã thay đổi. Vui lòng mở Parent Mode trên máy tính để xác nhận khóa mới bằng mã PIN."),
            SnapshotCommandResultCodes.LicenseRequired => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.PaywallRequired,
                null,
                "Chứng chỉ bản quyền trên máy tính chưa có quyền Xem nhanh. Hãy làm mới bản quyền hoặc kích hoạt gói."),
            SnapshotPartStatuses.CameraBusyOnlineClass => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.CameraBusyOnlineClass,
                null,
                "Webcam đang được sử dụng bởi ứng dụng học trực tuyến (Zoom/Google Meet/Teams). EduFocus không chiếm quyền camera để tránh gián đoạn buổi học."),
            SnapshotPartStatuses.NoCameraHardware => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.NoCameraHardware,
                null,
                "Không tìm thấy thiết bị webcam trên máy tính học sinh."),
            SnapshotCommandResultCodes.DesktopLocked => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.DesktopLocked,
                null,
                "Màn hình máy tính đang ở chế độ khóa của Windows."),
            _ => new LiveSnapshotCaptureOutcome(
                LiveSnapshotOutcomeStatus.Failed,
                null,
                string.IsNullOrWhiteSpace(command.ResultMessage)
                    ? "Không thể chụp ảnh nhanh từ máy tính vào lúc này."
                    : command.ResultMessage!),
        };
    }

    private static bool IsTerminal(RemoteCommandStatus status) =>
        status is RemoteCommandStatus.Succeeded
            or RemoteCommandStatus.Failed
            or RemoteCommandStatus.Expired
            or RemoteCommandStatus.Cancelled;

    private sealed class ViewerLeftForegroundException(string message) : OperationCanceledException(message);
}
