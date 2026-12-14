using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Core.Snapshots;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Snapshots;

public sealed class LiveSnapshotViewModelTests
{
    private static readonly Guid FamilyId = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444");
    private static readonly Guid DesktopId = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444");
    private static readonly Guid MobileId = Guid.Parse("cccccccc-1111-2222-3333-444444444444");

    [Fact]
    public async Task Biometric_cancellation_aborts_before_creating_remote_command()
    {
        var harness = new SnapshotMobileHarness(biometricAuthorized: false);
        await harness.ViewModel.InitializeAsync();

        await harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Api.CreateCommandCalls);
        Assert.False(harness.ViewModel.HasActiveSnapshot);
        Assert.False(harness.ViewModel.HasError);
        Assert.Contains("hủy", harness.ViewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unlicensed_family_redirects_to_paywall_without_prompting_biometric_or_sending_command()
    {
        var harness = new SnapshotMobileHarness(licensed: false);
        var paywallOpened = 0;
        harness.ViewModel.OpenPaywallRequested += () => paywallOpened++;

        await harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);

        Assert.Equal(1, paywallOpened);
        Assert.True(harness.ViewModel.IsPaywallRequired);
        Assert.Equal(0, harness.Auth.Calls);
        Assert.Equal(0, harness.Api.CreateCommandCalls);
    }

    [Fact]
    public async Task Full_e2ee_decrypt_wakes_on_wss_push_enforces_60s_cooldown_and_auto_purges_ram_after_120s()
    {
        var holdTimers = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task StepDelay(TimeSpan span, CancellationToken ct) =>
            !holdTimers.Task.IsCompleted
                ? holdTimers.Task.WaitAsync(ct)
                : Task.CompletedTask;

        var harness = new SnapshotMobileHarness(customVmDelay: StepDelay);
        var screenBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x42, 0x99, 0xFF, 0xD9 };
        var webcamBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x13, 0x37, 0xFF, 0xD9 };
        harness.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            screenBytes,
            SnapshotPartStatuses.Ok,
            webcamBytes);

        var decodedEvents = 0;
        var purgedEvents = 0;
        harness.ViewModel.SnapshotDecoded += () => decodedEvents++;
        harness.ViewModel.ImagesPurged += () => purgedEvents++;

        await harness.ViewModel.InitializeAsync();
        Assert.Contains("SHA-256", harness.ViewModel.KeyFingerprintText);

        await harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);

        Assert.Equal(1, harness.Api.RegisterKeyCalls);
        Assert.Equal(1, harness.Api.CreateCommandCalls);
        Assert.Equal(1, harness.Api.DownloadBlobCalls);
        Assert.Equal(1, decodedEvents);
        Assert.True(harness.ViewModel.HasActiveSnapshot);
        Assert.True(harness.ViewModel.HasScreenImage);
        Assert.True(harness.ViewModel.HasWebcamImage);
        Assert.Equal(60, harness.ViewModel.CooldownRemainingSeconds);
        Assert.Equal(120, harness.ViewModel.ViewerRemainingSeconds);
        Assert.False(harness.ViewModel.CanCapture);
        Assert.Equal(screenBytes, harness.ViewModel.GetScreenJpegCopyOrNull());
        Assert.Equal(webcamBytes, harness.ViewModel.GetWebcamJpegCopyOrNull());

        // Release the countdown timers so all 120 ticks complete and auto-purge zeroes RAM buffers
        holdTimers.TrySetResult(true);
        await Task.Yield();
        await Task.Delay(25);

        Assert.False(harness.ViewModel.HasActiveSnapshot);
        Assert.Equal(0, harness.ViewModel.CooldownRemainingSeconds);
        Assert.True(harness.ViewModel.CanCapture);
        Assert.Null(harness.ViewModel.GetScreenJpegCopyOrNull());
        Assert.Null(harness.ViewModel.GetWebcamJpegCopyOrNull());
        Assert.True(purgedEvents >= 1);
    }

    [Theory]
    [InlineData(SnapshotCommandResultCodes.ProtectionInactive, "Bảo vệ học tập")]
    [InlineData(SnapshotCommandResultCodes.ConsentNotGranted, "Parent Mode")]
    [InlineData(SnapshotCommandResultCodes.UntrustedRecipientKey, "X25519")]
    [InlineData(SnapshotPartStatuses.CameraBusyOnlineClass, "Zoom")]
    [InlineData(SnapshotCommandResultCodes.DesktopLocked, "khóa")]
    public async Task Desktop_rejection_codes_render_clear_vietnamese_guidance(
        string resultCode,
        string expectedFragment)
    {
        var harness = new SnapshotMobileHarness();
        harness.Api.TerminalCommandStatus = RemoteCommandStatus.Failed;
        harness.Api.TerminalResultCode = resultCode;

        await harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);

        Assert.False(harness.ViewModel.HasActiveSnapshot);
        Assert.True(harness.ViewModel.HasError);
        Assert.Contains(expectedFragment, harness.ViewModel.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Partial_capture_with_online_class_busy_webcam_displays_screen_and_friendly_webcam_notice()
    {
        var holdViewer = new TaskCompletionSource<bool>();
        var harness = new SnapshotMobileHarness(
            customVmDelay: (_, ct) => holdViewer.Task.WaitAsync(ct));
        var screenBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x77, 0xFF, 0xD9 };
        harness.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            screenBytes,
            SnapshotPartStatuses.CameraBusyOnlineClass,
            webcamBytes: null);

        await harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.HasActiveSnapshot);
        Assert.True(harness.ViewModel.HasScreenImage);
        Assert.False(harness.ViewModel.HasWebcamImage);
        Assert.True(harness.ViewModel.HasWebcamFallbackNotice);
        Assert.Contains("Zoom", harness.ViewModel.WebcamFallbackNotice, StringComparison.OrdinalIgnoreCase);

        harness.ViewModel.PurgeNow();
        Assert.False(harness.ViewModel.HasActiveSnapshot);
        Assert.Null(harness.ViewModel.GetScreenJpegCopyOrNull());
    }

    [Fact]
    public async Task Detaching_viewer_cancels_in_flight_capture_before_burn_on_read_and_window_deactivation_during_biometric_is_tolerated()
    {
        // 1. Verify DeriveX25519PublicKey matches GenerateX25519KeyPair for AndroidSnapshotKeyStore self-healing check
        var (priv, pub) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        Assert.Equal(pub, SnapshotEnvelopeCrypto.DeriveX25519PublicKey(priv));

        // 2. Window deactivation WHILE biometric dialog is open does NOT cancel capture once foregrounded
        var holdViewer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var authGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var authEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var harness1 = new SnapshotMobileHarness(
            customVmDelay: (_, ct) => holdViewer.Task.WaitAsync(ct),
            customAuthHook: async ct =>
            {
                authEntered.TrySetResult(true);
                return await authGate.Task.WaitAsync(ct);
            });
        harness1.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            [0xFF, 0xD8, 0x11, 0xFF, 0xD9],
            SnapshotPartStatuses.DisabledByConsent,
            null);

        harness1.ViewModel.OnViewerAttached();
        var captureDuringAuthTask = harness1.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        await authEntered.Task;
        Assert.True(harness1.Service.IsAwaitingSystemAuth);

        // Simulate Android OS PIN dialog temporarily deactivating the window, then resuming
        harness1.ViewModel.OnWindowBackgrounded();
        harness1.ViewModel.OnWindowForegrounded();
        authGate.TrySetResult(true);

        await captureDuringAuthTask;
        Assert.True(harness1.ViewModel.HasActiveSnapshot);
        harness1.ViewModel.PurgeNow();

        // 3. Closing/detaching the modal while waiting on Desktop cancels the token BEFORE DownloadSnapshotCiphertextAsync burns the blob!
        var pollEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var harness2 = new SnapshotMobileHarness(
            customServiceDelay: async (_, ct) =>
            {
                pollEntered.TrySetResult(true);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            });
        harness2.Api.FirstGetStatus = RemoteCommandStatus.Delivered;
        harness2.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            [0xFF, 0xD8, 0x22, 0xFF, 0xD9],
            SnapshotPartStatuses.Ok,
            null);

        harness2.ViewModel.OnViewerAttached();
        var inFlightTask = harness2.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        await pollEntered.Task;

        harness2.ViewModel.OnViewerDetached();
        await inFlightTask;

        Assert.Equal(0, harness2.Api.DownloadBlobCalls);
        Assert.False(harness2.ViewModel.HasActiveSnapshot);
        Assert.False(harness2.ViewModel.IsCapturing);
        Assert.Null(harness2.ViewModel.GetScreenJpegCopyOrNull());
    }

    [Fact]
    public async Task Server_429_codes_map_trial_cap_with_upgrade_cta_and_pre_subscribed_wss_signal_wakes_immediately()
    {
        var holdTimers = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // 1. Server 429 "trial_snapshot_limit_reached" displays 30/day message AND enables inline Upgrade CTA (IsPaywallRequired)
        var trialHarness = new SnapshotMobileHarness(customVmDelay: (_, ct) => holdTimers.Task.WaitAsync(ct));
        trialHarness.Api.CreateCommandException = new CloudApiException(
            429,
            "trial_snapshot_limit_reached",
            "Limit reached",
            retryAfter: TimeSpan.FromHours(4));

        await trialHarness.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        Assert.True(trialHarness.ViewModel.HasError);
        Assert.True(trialHarness.ViewModel.IsPaywallRequired);
        Assert.Contains("30 lượt", trialHarness.ViewModel.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // 2. Server 429 "rate_limited" displays 6/hour message WITHOUT forcing paywall CTA
        var hourlyHarness = new SnapshotMobileHarness(customVmDelay: (_, ct) => holdTimers.Task.WaitAsync(ct));
        hourlyHarness.Api.CreateCommandException = new CloudApiException(
            429,
            "rate_limited",
            "Hourly limit",
            retryAfter: TimeSpan.FromMinutes(15));

        await hourlyHarness.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        Assert.True(hourlyHarness.ViewModel.HasError);
        Assert.False(hourlyHarness.ViewModel.IsPaywallRequired);
        Assert.Contains("6 lượt", hourlyHarness.ViewModel.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // 3. WSS command_completed arriving DURING CreateCommandAsync (before WaitForCommandCompletionAsync starts)
        // wakes immediately WITHOUT calling _delay(PollInterval)!
        var serviceDelayCalls = 0;
        var fastHarness = new SnapshotMobileHarness(
            customVmDelay: (_, ct) => holdTimers.Task.WaitAsync(ct),
            customServiceDelay: (_, _) =>
            {
                Interlocked.Increment(ref serviceDelayCalls);
                return Task.CompletedTask;
            });
        fastHarness.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            [0xFF, 0xD8, 0x33, 0xFF, 0xD9],
            SnapshotPartStatuses.DisabledByConsent,
            null);

        await fastHarness.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        Assert.Equal(0, serviceDelayCalls);
        Assert.True(fastHarness.ViewModel.HasActiveSnapshot);
        fastHarness.ViewModel.ResetAllState();
        Assert.False(fastHarness.ViewModel.HasActiveSnapshot);
    }

    [Fact]
    public async Task Backgrounding_during_biometric_without_resuming_aborts_before_CreateCommand_and_FlagSecureScopeTracker_stays_balanced()
    {
        // 1. Parent triggers biometric prompt, then locks phone / switches apps while prompt finishes (no OnWindowForegrounded):
        // MUST abort strictly BEFORE POST /v1/commands and BEFORE GET /v1/snapshots/{id}/blob!
        var authGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var authEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var harness = new SnapshotMobileHarness(
            customAuthHook: async ct =>
            {
                authEntered.TrySetResult(true);
                return await authGate.Task.WaitAsync(ct);
            });
        harness.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            [0xFF, 0xD8, 0x55, 0xFF, 0xD9],
            SnapshotPartStatuses.Ok,
            null);

        harness.ViewModel.OnViewerAttached();
        var captureTask = harness.ViewModel.CaptureNowCommand.ExecuteAsync(null);
        await authEntered.Task;
        Assert.True(harness.Service.IsAwaitingSystemAuth);

        // App moves to background and stays backgrounded when auth completes:
        harness.ViewModel.OnWindowBackgrounded();
        authGate.TrySetResult(true);
        await captureTask;

        Assert.Equal(0, harness.Api.CreateCommandCalls);
        Assert.Equal(0, harness.Api.DownloadBlobCalls);
        Assert.False(harness.ViewModel.HasActiveSnapshot);
        Assert.False(harness.ViewModel.IsCapturing);

        // 2. FlagSecureScopeTracker: transient null Window never sets holdsScope=true or unbalances ActiveScopeCount!
        var tracker = new FlagSecureScopeTracker();
        var windowAvailable = false;
        var flagSecureActive = false;
        var page1Holds = false;
        var page2Holds = false;

        Assert.False(tracker.TryAcquire(
            ref page1Holds,
            () => windowAvailable ? (true, false) : (false, false)));
        Assert.False(page1Holds);
        Assert.Equal(0, tracker.ActiveScopeCount);

        // Window becomes available on Page 2 (or retry on foreground):
        windowAvailable = true;
        Assert.True(tracker.TryAcquire(
            ref page2Holds,
            () =>
            {
                flagSecureActive = true;
                return (true, false);
            }));
        Assert.True(page2Holds);
        Assert.True(flagSecureActive);
        Assert.Equal(1, tracker.ActiveScopeCount);

        // Releasing Page 1 (which failed to acquire) MUST NOT decrement Page 2's active FLAG_SECURE!
        tracker.Release(ref page1Holds, () => flagSecureActive = false);
        Assert.Equal(1, tracker.ActiveScopeCount);
        Assert.True(flagSecureActive);

        // Page 1 retries on foreground and acquires cleanly alongside Page 2:
        Assert.True(tracker.TryAcquire(ref page1Holds, () => (true, false)));
        Assert.Equal(2, tracker.ActiveScopeCount);

        tracker.Release(ref page2Holds, () => flagSecureActive = false);
        Assert.Equal(1, tracker.ActiveScopeCount);
        Assert.True(flagSecureActive);

        tracker.Release(ref page1Holds, () => flagSecureActive = false);
        Assert.Equal(0, tracker.ActiveScopeCount);
        Assert.False(flagSecureActive);
    }

    [Fact]
    public async Task Viewer_leaving_foreground_right_before_burn_on_read_propagates_OperationCanceledException_without_error_banner()
    {
        var harness = new SnapshotMobileHarness();
        harness.ConfigureServerEncryptedPayload(
            SnapshotPartStatuses.Ok,
            [0xFF, 0xD8, 0x88, 0xFF, 0xD9],
            SnapshotPartStatuses.Ok,
            null);

        // First foreground check (post-auth) returns true; second check (right before GET /blob) returns false
        // WITHOUT cancelling CancellationToken directly — simulating the race where window deactivates just as command completes!
        var foregroundChecks = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Service.RequestAndDecryptSnapshotAsync(
                DesktopId,
                "PC Học tập",
                SnapshotCaptureMode.Both,
                isViewerForeground: () => Interlocked.Increment(ref foregroundChecks) == 1,
                CancellationToken.None));

        Assert.Equal(2, foregroundChecks);
        Assert.Equal(1, harness.Api.CreateCommandCalls);
        Assert.Equal(0, harness.Api.DownloadBlobCalls);
    }

    private sealed class SnapshotMobileHarness
    {
        public SnapshotMobileHarness(
            bool licensed = true,
            bool biometricAuthorized = true,
            Func<TimeSpan, CancellationToken, Task>? customVmDelay = null,
            Func<TimeSpan, CancellationToken, Task>? customServiceDelay = null,
            Func<CancellationToken, Task<bool>>? customAuthHook = null)
        {
            var keyPair = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
            KeyPair = keyPair;
            KeyStore = new InMemorySnapshotKeyStore(keyPair);
            Auth = new StubSnapshotAuth(biometricAuthorized, customAuthHook);
            PushHub = new PushEventHub();

            State = new AppState
            {
                IsLinked = true,
                CloudBaseUrl = "https://cloud.edufocus.test",
                FamilyId = FamilyId,
                DeviceId = MobileId,
                DesktopName = "PC Góc học tập",
                TimeZone = "Asia/Ho_Chi_Minh",
            };

            Api = new StubSnapshotCloudApi(PushHub);
            var tokenStore = new MemoryTokenStore("efm_test_token");
            var settings = new ParentSettingsStore(new FakeKeyValueStore());
            var cache = new ParentDataCache(new FakeKeyValueStore());
            var sessionExpiry = new SessionExpiryService(tokenStore, State, settings, cache);

            SubscriptionStore = new SubscriptionStateStore(new StubBillingService(), State, PushHub);
            SubscriptionStore.Apply(new FamilySubscriptionStatusDto(
                FamilyId,
                licensed ? SubscriptionPlanCodes.B2CFamilyMonthly : SubscriptionPlanCodes.ExpiredUnlicensed,
                licensed ? "Gói Gia đình" : "Hết hạn",
                licensed ? SubscriptionStatusCode.Active : SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddDays(30),
                DateTimeOffset.UtcNow.AddDays(33),
                null,
                null,
                licensed
                    ? [EntitlementCodes.MobileAppAccess, EntitlementCodes.LiveSnapshot, EntitlementCodes.RemoteControl]
                    : [],
                MaxDesktopDevices: 3,
                MaxMobileDevices: 3,
                EvaluatedAtUtc: DateTimeOffset.UtcNow));

            Service = new LiveSnapshotService(
                Api,
                KeyStore,
                Auth,
                SubscriptionStore,
                State,
                sessionExpiry,
                PushHub,
                delay: customServiceDelay ?? ((_, _) => Task.CompletedTask));

            ViewModel = new LiveSnapshotViewModel(
                Service,
                State,
                delay: customVmDelay ?? ((_, _) => Task.CompletedTask));
            ViewModel.ConfigureTarget(DesktopId, "PC Góc học tập");
        }

        public (byte[] PrivateKey, byte[] PublicKey) KeyPair { get; }
        public InMemorySnapshotKeyStore KeyStore { get; }
        public StubSnapshotAuth Auth { get; }
        public PushEventHub PushHub { get; }
        public AppState State { get; }
        public StubSnapshotCloudApi Api { get; }
        public SubscriptionStateStore SubscriptionStore { get; }
        public LiveSnapshotService Service { get; }
        public LiveSnapshotViewModel ViewModel { get; }

        public void ConfigureServerEncryptedPayload(
            string screenStatus,
            byte[]? screenBytes,
            string webcamStatus,
            byte[]? webcamBytes)
        {
            Api.EnvelopeBuilder = (cmdId, expiresAt) =>
            {
                var manifest = new SnapshotPayloadManifestDto(
                    cmdId,
                    DateTimeOffset.UtcNow,
                    SnapshotCaptureMode.Both,
                    screenStatus,
                    screenBytes is not null ? Convert.ToBase64String(screenBytes) : null,
                    screenBytes is not null ? 1280 : null,
                    screenBytes is not null ? 720 : null,
                    webcamStatus,
                    webcamBytes is not null ? Convert.ToBase64String(webcamBytes) : null,
                    webcamBytes is not null ? 640 : null,
                    webcamBytes is not null ? 480 : null);

                return SnapshotEnvelopeCrypto.EncryptManifest(
                    manifest,
                    KeyPair.PublicKey,
                    FamilyId,
                    DesktopId,
                    MobileId,
                    expiresAt.ToUnixTimeSeconds());
            };
        }
    }

    private sealed class StubSnapshotAuth(
        bool authorized,
        Func<CancellationToken, Task<bool>>? customHook = null) : ILiveSnapshotAuthService
    {
        public int Calls { get; private set; }

        public Task<bool> AuthorizeSnapshotAsync(string desktopName, CancellationToken cancellationToken = default)
        {
            Calls++;
            return customHook is not null ? customHook(cancellationToken) : Task.FromResult(authorized);
        }
    }

    private sealed class StubBillingService : IBillingService
    {
        public Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubscriptionPlanDto>>([]);
        public Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<CheckoutSessionDto> CreateCheckoutAsync(string planCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(long orderCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(string voucherCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubSnapshotCloudApi(PushEventHub pushHub) : ICloudApiClient
    {
        private Guid _lastCommandId;
        private DateTimeOffset _lastExpiresAt;

        public int RegisterKeyCalls { get; private set; }
        public int CreateCommandCalls { get; private set; }
        public int DownloadBlobCalls { get; private set; }
        public CloudApiException? CreateCommandException { get; set; }
        public RemoteCommandStatus? FirstGetStatus { get; set; }
        public RemoteCommandStatus TerminalCommandStatus { get; set; } = RemoteCommandStatus.Succeeded;
        public string TerminalResultCode { get; set; } = SnapshotCommandResultCodes.Ok;
        public Func<Guid, DateTimeOffset, byte[]>? EnvelopeBuilder { get; set; }

        public Task<DeviceSnapshotKeyDto> RegisterSnapshotKeyAsync(
            RegisterSnapshotKeyRequest request,
            CancellationToken cancellationToken = default)
        {
            RegisterKeyCalls++;
            var pub = Convert.FromBase64String(request.PublicKeyBase64);
            return Task.FromResult(new DeviceSnapshotKeyDto(
                MobileId,
                "Pixel Phụ huynh",
                "android",
                request.PublicKeyBase64,
                SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(pub),
                DateTimeOffset.UtcNow));
        }

        public Task<CommandDto> CreateCommandAsync(
            CreateCommandRequest request,
            CancellationToken cancellationToken = default)
        {
            CreateCommandCalls++;
            if (CreateCommandException is { } ex)
                throw ex;

            _lastCommandId = Guid.NewGuid();
            _lastExpiresAt = DateTimeOffset.UtcNow.AddSeconds(60);
            var created = new CommandDto(
                _lastCommandId,
                request.TargetDeviceId,
                MobileId,
                request.Kind,
                RemoteCommandStatus.Pending,
                DateTimeOffset.UtcNow,
                _lastExpiresAt,
                SnapshotMode: request.SnapshotMode);

            // Simulate WSS command_completed push waking the client when command finishes immediately
            if (FirstGetStatus is null)
            {
                pushHub.Publish(new PushNotificationPayload(
                    PushNotificationType.CommandCompleted,
                    "command_completed",
                    null,
                    $"command_completed:{_lastCommandId:D}",
                    CommandId: _lastCommandId));
            }

            return Task.FromResult(created);
        }

        public Task<CommandDto> GetCommandAsync(Guid commandId, CancellationToken cancellationToken = default)
        {
            var status = FirstGetStatus ?? TerminalCommandStatus;
            FirstGetStatus = null;
            return Task.FromResult(new CommandDto(
                commandId,
                DesktopId,
                MobileId,
                RemoteCommandKind.CaptureSnapshot,
                status,
                DateTimeOffset.UtcNow,
                _lastExpiresAt,
                CompletedAtUtc: status == TerminalCommandStatus ? DateTimeOffset.UtcNow : null,
                ResultCode: status == TerminalCommandStatus ? TerminalResultCode : null,
                PayloadReadyAtUtc: status == RemoteCommandStatus.Succeeded ? DateTimeOffset.UtcNow : null));
        }

        public Task<byte[]> DownloadSnapshotCiphertextAsync(Guid commandId, CancellationToken cancellationToken = default)
        {
            DownloadBlobCalls++;
            if (EnvelopeBuilder is null)
                throw new InvalidOperationException("No envelope configured.");

            return Task.FromResult(EnvelopeBuilder(commandId, _lastExpiresAt));
        }

        public Task<TResponse> GetAsync<TResponse>(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PostAsync<TBody, TResponse>(string relativePath, TBody body, Uri cloudBaseUrl, bool authenticated = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task PostAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TResponse> PutAsync<TBody, TResponse>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, Uri cloudBaseUrl, string bearerToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync<TBody>(string relativePath, TBody body, bool authenticated = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
