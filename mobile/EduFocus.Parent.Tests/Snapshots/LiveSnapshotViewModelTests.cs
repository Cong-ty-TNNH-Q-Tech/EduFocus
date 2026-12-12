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

    private sealed class SnapshotMobileHarness
    {
        public SnapshotMobileHarness(
            bool licensed = true,
            bool biometricAuthorized = true,
            Func<TimeSpan, CancellationToken, Task>? customVmDelay = null)
        {
            var keyPair = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
            KeyPair = keyPair;
            KeyStore = new InMemorySnapshotKeyStore(keyPair);
            Auth = new StubSnapshotAuth(biometricAuthorized);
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
                delay: (_, _) => Task.CompletedTask);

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

    private sealed class StubSnapshotAuth(bool authorized) : ILiveSnapshotAuthService
    {
        public int Calls { get; private set; }

        public Task<bool> AuthorizeSnapshotAsync(string desktopName, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(authorized);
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

            // Simulate WSS command_completed push waking the client
            pushHub.Publish(new PushNotificationPayload(
                PushNotificationType.CommandCompleted,
                "command_completed",
                null,
                $"command_completed:{_lastCommandId:D}",
                CommandId: _lastCommandId));

            return Task.FromResult(created);
        }

        public Task<CommandDto> GetCommandAsync(Guid commandId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CommandDto(
                commandId,
                DesktopId,
                MobileId,
                RemoteCommandKind.CaptureSnapshot,
                TerminalCommandStatus,
                DateTimeOffset.UtcNow,
                _lastExpiresAt,
                CompletedAtUtc: DateTimeOffset.UtcNow,
                ResultCode: TerminalResultCode,
                PayloadReadyAtUtc: TerminalCommandStatus == RemoteCommandStatus.Succeeded ? DateTimeOffset.UtcNow : null));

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
