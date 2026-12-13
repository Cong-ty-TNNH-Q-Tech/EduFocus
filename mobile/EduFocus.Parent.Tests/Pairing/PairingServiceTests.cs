using System.Net;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Pairing;

public sealed class PairingServiceTests
{
    private const string NewFamilyId = "2b9f6f70-1f61-4d3e-9d7d-3a2f6b5c4d11";
    private const string NewDeviceId = "8e2c6b1a-7f3d-4a55-8c1f-0d9e7b6a5c33";
    private const string OldDeviceId = "0b5c9a5e-8f4a-4c6f-9f0b-2d3e4f5a6b7c";
    private const string SessionId = "6f7d1a6e-2f4f-4e3b-9b8e-7c1f5c0a1b2c";

    [Fact]
    public async Task Claim_stores_token_and_link_state()
    {
        var (service, handler, tokens, state, settings, _) = CreateService(_ => Claimed());

        var response = await service.ClaimAsync(
            new PairingClaim("abcd-2345", "https://cloud.example.com", Guid.Parse(SessionId)),
            Identity(),
            replaceExisting: false);

        Assert.Equal("efm_new-token", response.MobileToken);
        Assert.Equal("efm_new-token", tokens.Token);
        Assert.True(state.IsLinked);
        Assert.Equal(Guid.Parse(NewFamilyId), state.FamilyId);
        Assert.Equal(Guid.Parse(NewDeviceId), state.DeviceId);
        Assert.Equal("Student PC", state.DesktopName);
        Assert.Equal("Asia/Ho_Chi_Minh", state.TimeZone);
        Assert.Equal("https://cloud.example.com", state.CloudBaseUrl);
        Assert.Equal("https://cloud.example.com", settings.CloudBaseUrl);
        Assert.Equal(Guid.Parse(NewDeviceId), settings.DeviceId);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://cloud.example.com/v1/pairing/claim", request.RequestUri?.ToString());
        Assert.Null(request.Headers.Authorization);

        var body = handler.RequestBodies[0];
        Assert.Contains("\"code\":\"ABCD2345\"", body);
        Assert.Contains($"\"sessionId\":\"{SessionId}\"", body);
        Assert.Contains("\"deviceName\":\"Pixel test\"", body);
        Assert.Contains("\"platform\":\"android\"", body);
        Assert.Contains("\"timeZoneId\":\"Asia/Ho_Chi_Minh\"", body);
    }

    [Fact]
    public async Task Manual_claim_without_session_sends_no_session_id()
    {
        var (service, handler, _, _, _, _) = CreateService(_ => Claimed());

        await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://cloud.example.com", SessionId: null),
            Identity(),
            replaceExisting: false);

        Assert.DoesNotContain("\"sessionId\"", handler.RequestBodies[0]);
    }

    [Fact]
    public async Task Invalid_code_is_rejected_before_any_network_call()
    {
        var (service, handler, tokens, state, _, _) = CreateService(_ => Claimed());

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD23", "https://cloud.example.com", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.InvalidCode, exception.Failure);
        Assert.Empty(handler.Requests);
        Assert.Null(tokens.Token);
        Assert.False(state.IsLinked);
    }

    [Fact]
    public async Task Manual_claim_requires_server_url()
    {
        var (service, handler, _, _, _, _) = CreateService(_ => Claimed());

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", string.Empty, null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.Configuration, exception.Failure);
        Assert.Contains("địa chỉ máy chủ", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Http_is_rejected_outside_development()
    {
        var (service, _, _, _, _, _) = CreateService(_ => Claimed());

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "http://192.168.1.20:5281", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.Configuration, exception.Failure);
        Assert.Contains("HTTPS", exception.Message);
    }

    [Fact]
    public async Task Expired_code_maps_to_friendly_message()
    {
        var (service, _, tokens, _, _, _) = CreateService(_ => HttpStubs.Json(
            HttpStatusCode.Gone,
            """{"error":{"code":"pairing_unavailable","message":"Mã ghép nối không hợp lệ, đã dùng hoặc đã hết hạn."}}"""));

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "https://cloud.example.com", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.InvalidCode, exception.Failure);
        Assert.Contains("hết hạn", exception.Message);
        Assert.Null(tokens.Token);
    }

    [Fact]
    public async Task Rate_limit_exposes_retry_after()
    {
        var (service, _, _, _, _, _) = CreateService(_ => HttpStubs.RateLimited(
            """{"error":{"code":"rate_limited","message":"Quá nhiều yêu cầu. Vui lòng thử lại sau."}}""",
            120));

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "https://cloud.example.com", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.RateLimited, exception.Failure);
        Assert.Equal(TimeSpan.FromSeconds(120), exception.RetryAfter);
    }

    [Fact]
    public async Task Network_failure_maps_to_retryable_message()
    {
        var (service, _, _, _, _, _) = CreateService(_ => throw new HttpRequestException("offline"));

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "https://cloud.example.com", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.Network, exception.Failure);
        Assert.Contains("mạng", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Replace_claims_before_revoking_the_old_device()
    {
        var (service, handler, tokens, state, _, _) = CreateLinkedState(responder: request =>
            request.Method == HttpMethod.Delete
                ? HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}""")
                : Claimed());

        await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://new.example.com", null),
            Identity(),
            replaceExisting: true);

        Assert.Equal(2, handler.Requests.Count);
        var claim = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, claim.Method);
        Assert.Equal("https://new.example.com/v1/pairing/claim", claim.RequestUri?.ToString());
        Assert.Null(claim.Headers.Authorization);

        var revoke = handler.Requests[1];
        Assert.Equal(HttpMethod.Delete, revoke.Method);
        Assert.Equal($"https://cloud.example.com/v1/devices/{OldDeviceId}", revoke.RequestUri?.ToString());
        Assert.Equal("efm_old-token", revoke.Headers.Authorization?.Parameter);

        Assert.Equal("efm_new-token", tokens.Token);
        Assert.Equal(Guid.Parse(NewDeviceId), state.DeviceId);
        Assert.Equal("https://new.example.com", state.CloudBaseUrl);
    }

    [Fact]
    public async Task Replace_still_claims_when_old_token_revoke_fails()
    {
        var (service, handler, tokens, state, _, _) = CreateLinkedState(responder: request =>
            request.Method == HttpMethod.Delete
                ? HttpStubs.Json(HttpStatusCode.InternalServerError, "{}")
                : Claimed());

        await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://new.example.com", null),
            Identity(),
            replaceExisting: true);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("efm_new-token", tokens.Token);
        Assert.True(state.IsLinked);
        Assert.Equal(Guid.Parse(NewDeviceId), state.DeviceId);
    }

    [Fact]
    public async Task Successful_replacement_clears_the_previous_family_cache()
    {
        var (service, _, _, _, _, store) = CreateLinkedState(
            _ => Claimed(),
            seedCache: true);

        await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://new.example.com", null),
            Identity(),
            replaceExisting: true);

        Assert.Null(store.Get(ParentDataCache.DailyKey));
        Assert.Null(store.Get(ParentDataCache.NotificationsKey));
    }

    [Fact]
    public async Task Failed_replacement_keeps_the_existing_link_and_cache()
    {
        var (service, handler, tokens, state, settings, store) = CreateLinkedState(
            _ => HttpStubs.Json(
                HttpStatusCode.Gone,
                """{"error":{"code":"pairing_unavailable","message":"Mã ghép nối không hợp lệ, đã dùng hoặc đã hết hạn."}}"""),
            seedCache: true);

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "https://new.example.com", null),
                Identity(),
                replaceExisting: true));

        Assert.Equal(PairingFailure.InvalidCode, exception.Failure);
        Assert.Single(handler.Requests);
        Assert.Equal("efm_old-token", tokens.Token);
        Assert.True(state.IsLinked);
        Assert.Equal(Guid.Parse(OldDeviceId), state.DeviceId);
        Assert.Equal("https://cloud.example.com", state.CloudBaseUrl);
        Assert.Equal("https://cloud.example.com", settings.CloudBaseUrl);
        Assert.NotNull(store.Get(ParentDataCache.DailyKey));
    }

    [Fact]
    public async Task Linked_app_refuses_claim_without_replace_confirmation()
    {
        var (service, handler, tokens, _, _, _) = CreateLinkedState(_ => Claimed());

        var exception = await Assert.ThrowsAsync<PairingException>(
            () => service.ClaimAsync(
                new PairingClaim("ABCD2345", "https://new.example.com", null),
                Identity(),
                replaceExisting: false));

        Assert.Equal(PairingFailure.Configuration, exception.Failure);
        Assert.Empty(handler.Requests);
        Assert.Equal("efm_old-token", tokens.Token);
    }

    [Fact]
    public async Task Unlink_revokes_device_and_clears_token_but_keeps_server()
    {
        var (service, handler, tokens, state, settings, _) = CreateLinkedState(
            _ => HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}"""));

        await service.UnlinkAsync();

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Null(tokens.Token);
        Assert.False(state.IsLinked);
        Assert.Null(state.DeviceId);
        Assert.Null(state.FamilyId);
        Assert.Null(settings.FamilyId);
        Assert.Equal("https://cloud.example.com", settings.CloudBaseUrl);
        Assert.Equal("https://cloud.example.com", state.CloudBaseUrl);
    }

    [Fact]
    public async Task Unlink_without_token_clears_local_state_without_network()
    {
        var (service, handler, tokens, state, _, _) = CreateLinkedState(
            _ => HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}"""));
        await tokens.ClearAsync();

        await service.UnlinkAsync();

        Assert.Empty(handler.Requests);
        Assert.False(state.IsLinked);
        Assert.Null(state.DeviceId);
    }

    private static (PairingService Service, RecordingHttpMessageHandler Handler, MemoryTokenStore Tokens, AppState State, ParentSettingsStore Settings, FakeKeyValueStore Store)
        CreateService(
            Func<HttpRequestMessage, HttpResponseMessage> responder,
            string? token = null,
            bool allowInsecure = false,
            AppState? state = null)
    {
        var handler = new RecordingHttpMessageHandler(responder);
        var tokens = new MemoryTokenStore(token);
        var appState = state ?? new AppState();
        var store = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(store);
        var service = new PairingService(
            new CloudApiClient(new RecordingHttpClientFactory(handler), tokens, appState),
            tokens,
            appState,
            settings,
            new ParentDataCache(store),
            allowInsecure);
        return (service, handler, tokens, appState, settings, store);
    }

    private static (PairingService Service, RecordingHttpMessageHandler Handler, MemoryTokenStore Tokens, AppState State, ParentSettingsStore Settings, FakeKeyValueStore Store)
        CreateLinkedState(
            Func<HttpRequestMessage, HttpResponseMessage> responder,
            bool seedCache = false)
    {
        var state = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://cloud.example.com",
            FamilyId = Guid.Parse("11111111-2222-3333-4444-555555555555"),
            DeviceId = Guid.Parse(OldDeviceId),
            TimeZone = "Asia/Ho_Chi_Minh",
            DesktopName = "Old PC",
        };
        var (service, handler, tokens, appState, settings, store) =
            CreateService(responder, token: "efm_old-token", state: state);

        settings.CloudBaseUrl = "https://cloud.example.com";
        settings.FamilyId = state.FamilyId;
        settings.DeviceId = state.DeviceId;
        settings.DesktopName = state.DesktopName;
        settings.TimeZoneId = state.TimeZone;

        if (seedCache)
        {
            store.Set(ParentDataCache.DailyKey, "{\"cached\":true}");
            store.Set(ParentDataCache.NotificationsKey, "{\"cached\":true}");
        }

        return (service, handler, tokens, appState, settings, store);
    }

    [Fact]
    public async Task Re_pairing_does_not_mutate_app_state_cloud_url_before_claim_succeeds()
    {
        string? observedBaseUrlDuringClaim = null;
        AppState? capturedState = null;
        var handler = new RecordingHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/v1/pairing/claim")
            {
                observedBaseUrlDuringClaim = capturedState?.CloudBaseUrl;
                return HttpStubs.Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":\"pairing_expired\"}}");
            }
            return HttpStubs.Json(HttpStatusCode.NoContent, string.Empty);
        });
        capturedState = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://old.example.com",
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.Parse(OldDeviceId),
        };
        var store = new FakeKeyValueStore();
        var settings = new ParentSettingsStore(store)
        {
            CloudBaseUrl = "https://old.example.com",
            FamilyId = capturedState.FamilyId,
            DeviceId = capturedState.DeviceId,
        };
        var tokens = new MemoryTokenStore("efm_old-token");
        var service = new PairingService(
            new CloudApiClient(new RecordingHttpClientFactory(handler), tokens, capturedState),
            tokens,
            capturedState,
            settings,
            new ParentDataCache(store));

        await Assert.ThrowsAsync<PairingException>(() => service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://new.example.com", null),
            Identity(),
            replaceExisting: true));

        Assert.Equal("https://old.example.com", observedBaseUrlDuringClaim);
        Assert.Equal("https://old.example.com", capturedState.CloudBaseUrl);
    }

    [Fact]
    public async Task Unlink_clears_cache_and_local_link_even_when_token_store_read_throws()
    {
        var handler = new RecordingHttpMessageHandler(_ => HttpStubs.Json(HttpStatusCode.NoContent, string.Empty));
        var state = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://cloud.example.com",
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.Parse(OldDeviceId),
        };
        var store = new FakeKeyValueStore();
        store.Set(ParentDataCache.DailyKey, "{\"cached\":true}");
        store.Set(ParentDataCache.NotificationsKey, "{\"cached\":true}");
        var settings = new ParentSettingsStore(store)
        {
            CloudBaseUrl = "https://cloud.example.com",
            FamilyId = state.FamilyId,
            DeviceId = state.DeviceId,
        };
        var throwingTokens = new ThrowingReadTokenStore();
        var service = new PairingService(
            new CloudApiClient(new RecordingHttpClientFactory(handler), throwingTokens, state),
            throwingTokens,
            state,
            settings,
            new ParentDataCache(store));

        await service.UnlinkAsync();

        Assert.False(state.IsLinked);
        Assert.Null(settings.DeviceId);
        Assert.True(throwingTokens.Cleared);
        Assert.Null(store.Get(ParentDataCache.DailyKey));
        Assert.Null(store.Get(ParentDataCache.NotificationsKey));
    }

    [Fact]
    public async Task Re_pairing_clears_stale_push_endpoint_and_app_version()
    {
        var (service, _, _, _, settings, _) = CreateLinkedState(_ => Claimed());
        settings.SetPushEndpoint(new PushEndpointRegistration(
            "https://ntfy.sh/up-old",
            "p256dh-old",
            "auth-old"));
        settings.PushVapidPublicKey = "vapid-old";
        settings.PushAppVersion = "1.0.0";

        await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://new.example.com", null),
            Identity(),
            replaceExisting: true);

        Assert.Null(settings.GetPushEndpoint());
        Assert.Null(settings.PushVapidPublicKey);
        Assert.Null(settings.PushAppVersion);
    }

    [Fact]
    public async Task Offline_unlink_severs_active_session_immediately_and_retains_pending_revoke_until_retry_succeeds()
    {
        var online = false;
        var (service, handler, tokens, state, settings, store) = CreateLinkedState(
            responder: _ => online
                ? HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}""")
                : throw new HttpRequestException("offline"),
            seedCache: true);

        var outcome = await service.UnlinkWithStatusAsync();

        Assert.Equal(UnlinkOutcome.PendingRevoke, outcome);
        Assert.False(state.IsLinked);
        Assert.Null(state.FamilyId);
        Assert.Null(state.DeviceId);
        Assert.Null(tokens.Token);
        Assert.Null(store.Get(ParentDataCache.DailyKey));
        Assert.Null(store.Get(ParentDataCache.NotificationsKey));

        // Token and target device ID remain staged in the dedicated PendingRevoke slot.
        Assert.True(state.HasPendingRevoke);
        Assert.True(settings.HasPendingRevoke);
        Assert.Equal(Guid.Parse(OldDeviceId), settings.PendingRevokeDeviceId);
        Assert.Equal("https://cloud.example.com", settings.PendingRevokeCloudBaseUrl);
        Assert.Equal("efm_old-token", tokens.PendingRevokeToken);

        // Still offline -> retry returns false and preserves PendingRevoke.
        Assert.False(await service.RetryPendingRevokeAsync());
        Assert.True(state.HasPendingRevoke);
        Assert.Equal("efm_old-token", tokens.PendingRevokeToken);

        // Network restored -> retry revokes token on server and purges PendingRevoke.
        online = true;
        Assert.True(await service.RetryPendingRevokeAsync());

        Assert.False(state.HasPendingRevoke);
        Assert.False(settings.HasPendingRevoke);
        Assert.Null(tokens.PendingRevokeToken);
        var lastReq = handler.LastRequest!;
        Assert.Equal(HttpMethod.Delete, lastReq.Method);
        Assert.Equal($"https://cloud.example.com/v1/devices/{OldDeviceId}", lastReq.RequestUri?.ToString());
        Assert.Equal("efm_old-token", lastReq.Headers.Authorization?.Parameter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Unlink_with_401_or_404_treats_token_as_already_revoked_and_clears_pending_state(
        HttpStatusCode statusCode)
    {
        var (service, _, tokens, state, settings, _) = CreateLinkedState(
            _ => HttpStubs.Json(statusCode, """{"error":{"code":"not_found"}}"""));

        var outcome = await service.UnlinkWithStatusAsync();

        Assert.Equal(UnlinkOutcome.Revoked, outcome);
        Assert.False(state.IsLinked);
        Assert.False(state.HasPendingRevoke);
        Assert.False(settings.HasPendingRevoke);
        Assert.Null(tokens.Token);
        Assert.Null(tokens.PendingRevokeToken);
    }

    [Fact]
    public async Task Unlink_with_503_retains_pending_revoke_for_later_retry()
    {
        var (service, _, tokens, state, settings, _) = CreateLinkedState(
            _ => HttpStubs.Json(HttpStatusCode.ServiceUnavailable, """{"error":{"code":"unavailable"}}"""));

        var outcome = await service.UnlinkWithStatusAsync();

        Assert.Equal(UnlinkOutcome.PendingRevoke, outcome);
        Assert.False(state.IsLinked);
        Assert.True(state.HasPendingRevoke);
        Assert.True(settings.HasPendingRevoke);
        Assert.Equal("efm_old-token", tokens.PendingRevokeToken);
    }

    [Fact]
    public async Task Qr_subpath_is_preserved_end_to_end_across_claim_and_unlink_revocation()
    {
        var rawQr = EduFocus.Cloud.Contracts.Pairing.PairingUri.Build(
            "https://cloud.example.com/edufocus/",
            Guid.Parse(SessionId),
            "ABCD2345");
        Assert.True(PairingPayloadParser.TryParse(rawQr, false, out var payload, out _));
        Assert.Equal("https://cloud.example.com/edufocus", payload!.CloudBaseUrl);

        var (service, handler, _, state, settings, _) = CreateService(request =>
            request.Method == HttpMethod.Delete
                ? HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}""")
                : Claimed());

        await service.ClaimAsync(
            new PairingClaim(payload.Code, payload.CloudBaseUrl, payload.SessionId),
            Identity(),
            replaceExisting: false);

        Assert.Equal("https://cloud.example.com/edufocus", state.CloudBaseUrl);
        Assert.Equal("https://cloud.example.com/edufocus", settings.CloudBaseUrl);
        Assert.Equal(
            "https://cloud.example.com/edufocus/v1/pairing/claim",
            handler.Requests[0].RequestUri?.ToString());

        var unlinkOutcome = await service.UnlinkWithStatusAsync();
        Assert.Equal(UnlinkOutcome.Revoked, unlinkOutcome);
        Assert.Equal(
            $"https://cloud.example.com/edufocus/v1/devices/{NewDeviceId}",
            handler.Requests[1].RequestUri?.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Unlink_with_400_or_403_never_claims_revoked_and_retains_pending_revoke(
        HttpStatusCode statusCode)
    {
        var (service, _, tokens, state, settings, _) = CreateLinkedState(
            _ => HttpStubs.Json(statusCode, """{"error":{"code":"forbidden"}}"""));

        var outcome = await service.UnlinkWithStatusAsync();

        Assert.Equal(UnlinkOutcome.PendingRevoke, outcome);
        Assert.False(state.IsLinked);
        Assert.True(state.HasPendingRevoke);
        Assert.True(settings.HasPendingRevoke);
        Assert.Equal("efm_old-token", tokens.PendingRevokeToken);
    }

    [Fact]
    public async Task Unlink_when_pending_slot_write_fails_reports_LocalOnlyUnconfirmed_unless_direct_revoke_succeeds()
    {
        var allowDelete = false;
        var handler = new RecordingHttpMessageHandler(_ =>
            allowDelete
                ? HttpStubs.Json(HttpStatusCode.OK, """{"ok":true}""")
                : HttpStubs.Json(HttpStatusCode.Forbidden, """{"error":{"code":"forbidden"}}"""));

        // 1. Pending slot fails AND server returns 403 -> LocalOnlyUnconfirmed (never Revoked!).
        var state1 = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://cloud.example.com",
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.Parse(OldDeviceId),
        };
        var store1 = new FakeKeyValueStore();
        var settings1 = new ParentSettingsStore(store1)
        {
            CloudBaseUrl = state1.CloudBaseUrl,
            FamilyId = state1.FamilyId,
            DeviceId = state1.DeviceId,
        };
        var tokens1 = new ThrowingPendingSlotTokenStore("efm_old-token");
        var service1 = new PairingService(
            new CloudApiClient(new RecordingHttpClientFactory(handler), tokens1, state1),
            tokens1,
            state1,
            settings1,
            new ParentDataCache(store1));

        var unconfirmedOutcome = await service1.UnlinkWithStatusAsync();
        Assert.Equal(UnlinkOutcome.LocalOnlyUnconfirmed, unconfirmedOutcome);
        Assert.False(state1.IsLinked);
        Assert.False(settings1.HasPendingRevoke);

        // 2. Pending slot fails BUT direct server DELETE succeeds -> Revoked.
        allowDelete = true;
        var state2 = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://cloud.example.com",
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.Parse(OldDeviceId),
        };
        var store2 = new FakeKeyValueStore();
        var settings2 = new ParentSettingsStore(store2)
        {
            CloudBaseUrl = state2.CloudBaseUrl,
            FamilyId = state2.FamilyId,
            DeviceId = state2.DeviceId,
        };
        var tokens2 = new ThrowingPendingSlotTokenStore("efm_old-token");
        var service2 = new PairingService(
            new CloudApiClient(new RecordingHttpClientFactory(handler), tokens2, state2),
            tokens2,
            state2,
            settings2,
            new ParentDataCache(store2));

        var confirmedOutcome = await service2.UnlinkWithStatusAsync();
        Assert.Equal(UnlinkOutcome.Revoked, confirmedOutcome);
    }

    [Fact]
    public async Task Re_pairing_from_server_A_to_server_B_never_leaks_server_B_token_to_server_A_or_self_wipes_on_401()
    {
        var tokenSavedMidTransition = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releasePostSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preTransitionGetEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releasePreTransitionGet = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tokens = new GatedTransitionTokenStore(
            "efm_server_a_old_token",
            tokenSavedMidTransition,
            releasePostSave,
            preTransitionGetEntered,
            releasePreTransitionGet);

        var store = new FakeKeyValueStore();
        var state = new AppState
        {
            IsLinked = true,
            CloudBaseUrl = "https://server-a.example.com",
            FamilyId = Guid.NewGuid(),
            DeviceId = Guid.Parse(OldDeviceId),
        };
        var settings = new ParentSettingsStore(store)
        {
            CloudBaseUrl = "https://server-a.example.com",
            FamilyId = state.FamilyId,
            DeviceId = state.DeviceId,
        };
        var cache = new ParentDataCache(store);
        var sessionExpiry = new SessionExpiryService(tokens, state, settings, cache);
        var restorer = new LinkStateRestorer(tokens, settings, cache, state);

        var handler = new RecordingHttpMessageHandler(req =>
        {
            if (req.RequestUri!.Host.Equals("server-b.example.com", StringComparison.OrdinalIgnoreCase)
                && req.RequestUri.AbsolutePath == "/v1/pairing/claim")
            {
                return HttpStubs.Json(HttpStatusCode.OK, $$"""
                    {"mobileToken":"efm_server_b_new_token",
                     "familyId":"{{NewFamilyId}}",
                     "deviceId":"{{NewDeviceId}}",
                     "desktopName":"Server B PC",
                     "timeZoneId":"Asia/Ho_Chi_Minh",
                     "linkedAtUtc":"2026-11-17T08:00:00+00:00"}
                    """);
            }

            if (req.RequestUri.Host.Equals("server-a.example.com", StringComparison.OrdinalIgnoreCase)
                && req.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });

        var api = new CloudApiClient(new RecordingHttpClientFactory(handler), tokens, state);
        var service = new PairingService(api, tokens, state, settings, cache, sessionExpiry: sessionExpiry);

        // 1. Start a background authenticated request targeting Server A BEFORE re-pairing starts,
        //    suspended inside GetTokenAsync() right before Server B's token is saved.
        tokens.PauseNextGetToken = true;
        var inFlightServerARequest = api.GetAsync<object>("/v1/reports/daily");
        await preTransitionGetEntered.Task;

        // 2. Start re-pairing to Server B; pause right AFTER SaveTokenAsync("efm_server_b_new_token")
        //    before CommitLinkTransition runs.
        var claimTask = service.ClaimAsync(
            new PairingClaim("ABCD-2345", "https://server-b.example.com", Guid.Parse(SessionId)),
            Identity(),
            replaceExisting: true);
        await tokenSavedMidTransition.Task;

        Assert.True(state.IsLinkTransitioning);
        var midGen = state.LinkGeneration;

        // 3. Release the pre-transition request (it now reads efm_server_b_new_token from store!):
        //    CloudApiClient MUST detect the link transition and abort BEFORE touching HttpClient!
        releasePreTransitionGet.TrySetResult();
        var abortedEx = await Assert.ThrowsAsync<CloudApiException>(() => inFlightServerARequest);
        Assert.Equal("link_transitioning", abortedEx.Code);

        // 4. Any new background request, LinkStateRestorer, or SessionExpiry 401 during transition must not leak or wipe.
        var duringEx = await Assert.ThrowsAsync<CloudApiException>(() => api.GetAsync<object>("/v1/reports/daily"));
        Assert.Equal("link_transitioning", duringEx.Code);
        _ = await restorer.RestoreAsync();
        await sessionExpiry.HandleUnauthorizedAsync(midGen);
        Assert.Equal("efm_server_b_new_token", tokens.Token);

        // 5. Complete CommitLinkTransition and verify Server B is active and Server B's token NEVER reached Server A.
        releasePostSave.TrySetResult();
        var claimed = await claimTask;
        Assert.Equal("efm_server_b_new_token", claimed.MobileToken);
        Assert.False(state.IsLinkTransitioning);
        Assert.True(state.IsLinked);
        Assert.Equal("https://server-b.example.com", state.CloudBaseUrl);
        Assert.Equal("efm_server_b_new_token", tokens.Token);

        foreach (var req in handler.Requests)
        {
            if (req.RequestUri!.Host.Equals("server-a.example.com", StringComparison.OrdinalIgnoreCase))
            {
                Assert.NotEqual("efm_server_b_new_token", req.Headers.Authorization?.Parameter);
            }
        }
    }

    private sealed class GatedTransitionTokenStore(
        string initialToken,
        TaskCompletionSource tokenSavedMidTransition,
        TaskCompletionSource releasePostSave,
        TaskCompletionSource preTransitionGetEntered,
        TaskCompletionSource releasePreTransitionGet) : ITokenStore
    {
        private string? _token = initialToken;

        public volatile bool PauseNextGetToken;

        public string? Token => _token;

        public async Task<string?> GetTokenAsync(CancellationToken cancellationToken = default)
        {
            if (PauseNextGetToken)
            {
                PauseNextGetToken = false;
                preTransitionGetEntered.TrySetResult();
                await releasePreTransitionGet.Task.WaitAsync(cancellationToken);
            }

            return _token;
        }

        public async Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            _token = token;
            tokenSavedMidTransition.TrySetResult();
            await releasePostSave.Task.WaitAsync(cancellationToken);
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _token = null;
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingPendingSlotTokenStore(string initialToken) : ITokenStore
    {
        private string? _token = initialToken;

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_token);

        public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            _token = token;
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _token = null;
            return Task.CompletedTask;
        }

        public Task SavePendingRevokeTokenAsync(string token, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("SecureStorage unavailable for pending slot.");
    }

    private sealed class ThrowingReadTokenStore : ITokenStore
    {
        public bool Cleared { get; private set; }

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Keystore corrupted.");

        public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            Cleared = true;
            return Task.CompletedTask;
        }
    }

    private static MobileDeviceIdentity Identity() =>
        new("Pixel test", "android", "0.1.0", "Asia/Ho_Chi_Minh");

    private static HttpResponseMessage Claimed() =>
        HttpStubs.Json(HttpStatusCode.OK, $$"""
            {"mobileToken":"efm_new-token",
             "familyId":"{{NewFamilyId}}",
             "deviceId":"{{NewDeviceId}}",
             "desktopName":"Student PC",
             "timeZoneId":"Asia/Ho_Chi_Minh",
             "linkedAtUtc":"2026-11-17T08:00:00+00:00"}
            """);

    [Fact]
    public async Task Same_server_multi_pc_adoption_sends_bearer_token_preserves_family_state_and_never_self_revokes()
    {
        const string existingFamilyId = "11111111-2222-3333-4444-555555555555";
        var (service, handler, tokens, state, settings, store) = CreateLinkedState(
            responder: _ => HttpStubs.Json(HttpStatusCode.OK, $$"""
                {"mobileToken":"efm_old-token",
                 "familyId":"{{existingFamilyId}}",
                 "deviceId":"{{OldDeviceId}}",
                 "desktopName":"Student PC 2",
                 "timeZoneId":"Asia/Ho_Chi_Minh",
                 "linkedAtUtc":"2026-12-13T10:00:00+00:00"}
                """),
            seedCache: true);

        var lastSeen = new DateTimeOffset(2026, 12, 13, 9, 30, 0, TimeSpan.Zero);
        settings.QuietHoursOnboardingDone = true;
        settings.PushWebSocketEnabled = true;
        settings.NotificationsLastSeenUtc = lastSeen;

        var response = await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://cloud.example.com", Guid.Parse(SessionId)),
            Identity(),
            replaceExisting: true);

        Assert.Equal(Guid.Parse(existingFamilyId), response.FamilyId);
        Assert.Equal(Guid.Parse(OldDeviceId), response.DeviceId);
        Assert.Equal("Student PC 2", state.DesktopName);

        // Must send ONLY 1 request (authenticated POST /v1/pairing/claim) and NEVER self-revoke DELETE /v1/devices/{OldDeviceId}!
        var claimReq = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, claimReq.Method);
        Assert.Equal("Bearer", claimReq.Headers.Authorization?.Scheme);
        Assert.Equal("efm_old-token", claimReq.Headers.Authorization?.Parameter);

        Assert.Equal("efm_old-token", tokens.Token);
        Assert.NotNull(store.Get(ParentDataCache.DailyKey));
        Assert.NotNull(store.Get(ParentDataCache.NotificationsKey));
        Assert.True(settings.QuietHoursOnboardingDone);
        Assert.True(settings.PushWebSocketEnabled);
        Assert.Equal(lastSeen, settings.NotificationsLastSeenUtc);
        Assert.False(settings.HasPendingRevoke);
    }

    [Fact]
    public async Task Same_server_claim_falls_back_to_anonymous_when_previous_bearer_token_was_revoked_401()
    {
        var callCount = 0;
        var (service, handler, tokens, state, settings, store) = CreateLinkedState(
            responder: request =>
            {
                callCount++;
                if (callCount == 1 && request.Headers.Authorization is not null)
                {
                    return HttpStubs.Json(
                        HttpStatusCode.Unauthorized,
                        """{"error":{"code":"unauthorized","message":"Thiết bị điện thoại đã bị thu hồi."}}""");
                }

                return Claimed();
            },
            seedCache: true);

        settings.QuietHoursOnboardingDone = true;

        var response = await service.ClaimAsync(
            new PairingClaim("ABCD2345", "https://cloud.example.com", null),
            Identity(),
            replaceExisting: true);

        Assert.Equal(Guid.Parse(NewFamilyId), response.FamilyId);
        Assert.Equal(Guid.Parse(NewDeviceId), state.DeviceId);
        Assert.Equal("efm_new-token", tokens.Token);

        // Request 1: authenticated claim (401); Request 2: anonymous fallback claim (200); NO redundant DELETE!
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("efm_old-token", handler.Requests[0].Headers.Authorization?.Parameter);
        Assert.Null(handler.Requests[1].Headers.Authorization);
        Assert.Null(store.Get(ParentDataCache.DailyKey));
        Assert.False(settings.QuietHoursOnboardingDone);
    }
}
