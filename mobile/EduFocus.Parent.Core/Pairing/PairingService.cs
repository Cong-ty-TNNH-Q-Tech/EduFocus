using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Pairing;

public sealed record MobileDeviceIdentity(
    string DeviceName,
    string Platform,
    string? AppVersion = null,
    string? TimeZoneId = null);

public enum PairingFailure
{
    InvalidCode,
    RateLimited,
    Network,
    Server,
    Configuration,
}

public enum UnlinkOutcome
{
    Revoked,
    PendingRevoke,
    LocalOnlyUnconfirmed,
}

public sealed class PairingException : Exception
{
    public PairingException(string message, PairingFailure failure, TimeSpan? retryAfter = null)
        : base(message)
    {
        Failure = failure;
        RetryAfter = retryAfter;
    }

    public PairingFailure Failure { get; }

    public TimeSpan? RetryAfter { get; }
}

public sealed record PairingClaim(string Code, string CloudBaseUrl, Guid? SessionId);

public interface IPairingService
{
    Task<ClaimPairingResponse> ClaimAsync(
        PairingClaim claim,
        MobileDeviceIdentity identity,
        bool replaceExisting,
        CancellationToken cancellationToken = default);

    Task UnlinkAsync(CancellationToken cancellationToken = default);

    Task<UnlinkOutcome> UnlinkWithStatusAsync(CancellationToken cancellationToken = default) =>
        UnlinkDefaultAsync(cancellationToken);

    Task<bool> RetryPendingRevokeAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    private async Task<UnlinkOutcome> UnlinkDefaultAsync(CancellationToken cancellationToken)
    {
        await UnlinkAsync(cancellationToken);
        return UnlinkOutcome.Revoked;
    }
}

/// <summary>
/// Claims a pairing code against the cloud, stores the mobile token only in
/// <see cref="ITokenStore"/> (SecureStorage on the app) and keeps non-secret
/// link data in preferences. Tokens and codes never appear in exception
/// messages or logs. When an unlink or re-pair cannot reach the server to
/// revoke the old device token, the token is moved to the dedicated
/// pending-revoke slot (#153) so sync/push stops immediately while the server
/// revocation can still be retried once online.
/// </summary>
public sealed class PairingService(
    ICloudApiClient api,
    ITokenStore tokenStore,
    AppState appState,
    ParentSettingsStore settings,
    ParentDataCache cache,
    bool allowInsecureEndpoints = false,
    SessionExpiryService? sessionExpiry = null) : IPairingService
{
    private const string ClaimPath = "/v1/pairing/claim";
    private const string LinkedElsewhereMessage =
        "Ứng dụng đã ghép nối với một máy tính khác. Hãy xác nhận thay thế trước khi ghép nối lại.";

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<ClaimPairingResponse> ClaimAsync(
        PairingClaim claim,
        MobileDeviceIdentity identity,
        bool replaceExisting,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await ClaimCoreAsync(claim, identity, replaceExisting, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ClaimPairingResponse> ClaimCoreAsync(
        PairingClaim claim,
        MobileDeviceIdentity identity,
        bool replaceExisting,
        CancellationToken cancellationToken)
    {
        if (!PairingCodeInput.TryNormalize(claim.Code, out var code))
            throw new PairingException(PairingCodeInput.Hint, PairingFailure.InvalidCode);

        var deviceName = identity.DeviceName?.Trim() ?? string.Empty;
        if (deviceName.Length is 0 or > 128)
            throw new PairingException("Tên thiết bị không hợp lệ.", PairingFailure.Configuration);

        var platform = identity.Platform?.Trim() ?? string.Empty;
        if (platform.Length is 0 or > 32)
            throw new PairingException("Nền tảng không hợp lệ.", PairingFailure.Configuration);

        if (!CloudServerUrl.TryNormalize(
                claim.CloudBaseUrl,
                allowInsecureEndpoints,
                out var cloudBaseUrl,
                out var urlError))
        {
            throw new PairingException(
                urlError ?? "Địa chỉ cloud không hợp lệ.",
                PairingFailure.Configuration);
        }

        if (appState.IsLinked && !replaceExisting)
            throw new PairingException(LinkedElsewhereMessage, PairingFailure.Configuration);

        if (settings.HasPendingRevoke)
            await RetryPendingRevokeCoreAsync(cancellationToken);

        var wasLinked = appState.IsLinked;
        var previousBaseUrl = appState.CloudBaseUrl ?? settings.CloudBaseUrl;
        var previousFamilyId = appState.FamilyId ?? settings.FamilyId;
        var previousDeviceId = appState.DeviceId ?? settings.DeviceId;
        var previousToken = wasLinked && previousDeviceId is not null
            ? await TryReadTokenAsync(cancellationToken)
            : null;

        var normalizedUrl = cloudBaseUrl!.GetLeftPart(UriPartial.Path).TrimEnd('/');
        var hasPreviousBaseUri = TryParseBaseUrl(previousBaseUrl, out var previousBaseUri);
        var sameCloudOrigin = wasLinked
            && !string.IsNullOrWhiteSpace(previousToken)
            && hasPreviousBaseUri
            && Uri.Compare(
                previousBaseUri,
                cloudBaseUrl!,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) == 0;

        var claimRequest = new ClaimPairingRequest(
            code,
            deviceName,
            platform,
            Truncate(identity.AppVersion, 32),
            claim.SessionId?.ToString("D"),
            Truncate(identity.TimeZoneId, 64));

        ClaimPairingResponse response;
        var previousTokenAlreadyRevoked = false;
        try
        {
            try
            {
                response = await api.PostAsync<ClaimPairingRequest, ClaimPairingResponse>(
                    ClaimPath,
                    claimRequest,
                    cloudBaseUrl!,
                    authenticated: sameCloudOrigin,
                    cancellationToken);
            }
            catch (CloudApiException ex) when (sameCloudOrigin && ex.StatusCode == 401)
            {
                // The phone's previous bearer token was already revoked remotely;
                // fall back cleanly to an unauthenticated claim so re-pairing still succeeds (#234).
                previousTokenAlreadyRevoked = true;
                response = await api.PostAsync<ClaimPairingRequest, ClaimPairingResponse>(
                    ClaimPath,
                    claimRequest,
                    cloudBaseUrl!,
                    authenticated: false,
                    cancellationToken);
            }
        }
        catch (CloudApiException ex)
        {
            throw Map(ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new PairingException(
                "Không kết nối được máy chủ cloud. Kiểm tra mạng và thử lại.",
                PairingFailure.Network);
        }

        // Synchronize with SessionExpiryService and mark the link as transitioning
        // BEFORE writing the new token so concurrent HTTP/WSS background workers
        // never send the new token to the previous server URL or self-wipe on 401 (#169, #217).
        if (sessionExpiry is not null)
        {
            await sessionExpiry.PrepareForLinkTransitionAsync(markTransitioning: true, cancellationToken);
        }
        else
        {
            appState.BeginLinkTransition();
        }

        // The server has committed the claim; store the new token before the
        // old link is forgotten locally.
        try
        {
            await tokenStore.SaveTokenAsync(response.MobileToken, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            appState.EndLinkTransition();
            throw;
        }
        catch (Exception)
        {
            appState.EndLinkTransition();
            throw new PairingException(
                "Đã ghép nối nhưng chưa lưu được mã truy cập trên máy này. Hãy nhờ máy tính tạo mã mới.",
                PairingFailure.Configuration);
        }

        var preservedExistingFamily = sameCloudOrigin
            && !previousTokenAlreadyRevoked
            && previousFamilyId is { } existingFamilyId
            && existingFamilyId == response.FamilyId;
        var preservedExistingDevice = sameCloudOrigin
            && !previousTokenAlreadyRevoked
            && previousDeviceId is { } existingDeviceId
            && existingDeviceId == response.DeviceId;

        if (!preservedExistingFamily)
        {
            // Cached reports and push state belong to a different family; drop them before
            // the new family link becomes visible to the screens.
            cache.Clear();
            settings.ClearPushEndpoint();
            settings.PushVapidPublicKey = null;
            settings.PushAppVersion = null;
            settings.PushWebSocketEnabled = false;
            settings.QuietHoursOnboardingDone = false;
            settings.NotificationsLastSeenUtc = null;
        }

        settings.CloudBaseUrl = normalizedUrl;
        settings.FamilyId = response.FamilyId;
        settings.DeviceId = response.DeviceId;
        settings.DesktopName = response.DesktopName;
        settings.TimeZoneId = response.TimeZoneId;

        appState.CommitLinkTransition(
            normalizedUrl,
            response.FamilyId,
            response.DeviceId,
            response.TimeZoneId,
            response.DesktopName);

        // Retire the replaced device only when switching to a DIFFERENT mobile device registration.
        // Never self-revoke when adopting a 2nd student PC into the same family or idempotently
        // re-claiming on the same family (#234).
        if (wasLinked
            && !preservedExistingDevice
            && !previousTokenAlreadyRevoked
            && previousDeviceId is { } oldDeviceId
            && !string.IsNullOrWhiteSpace(previousToken)
            && hasPreviousBaseUri)
        {
            var revoked = await TryRevokeDeviceCoreAsync(
                previousBaseUri,
                previousToken,
                oldDeviceId,
                cancellationToken);
            if (!revoked)
            {
                _ = await TryStagePendingRevokeAsync(oldDeviceId, previousBaseUri, previousToken, cancellationToken);
            }
        }

        return response;
    }

    public async Task UnlinkAsync(CancellationToken cancellationToken = default) =>
        _ = await UnlinkWithStatusAsync(cancellationToken);

    public async Task<UnlinkOutcome> UnlinkWithStatusAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var wasLinked = appState.IsLinked || settings.DeviceId is not null;
            var deviceId = appState.DeviceId ?? settings.DeviceId;
            var baseUrl = appState.CloudBaseUrl ?? settings.CloudBaseUrl;
            var token = deviceId is not null
                ? await TryReadTokenAsync(cancellationToken)
                : null;

            // Immediately sever the active local session, push configuration and
            // cached family data regardless of network reachability.
            if (sessionExpiry is not null)
            {
                await sessionExpiry.PrepareForLinkTransitionAsync(markTransitioning: true, cancellationToken);
            }
            else
            {
                appState.BeginLinkTransition();
            }

            await ClearLocalLinkAsync(cancellationToken);

            if (deviceId is not { } id)
            {
                if (settings.HasPendingRevoke)
                {
                    var retried = await RetryPendingRevokeCoreAsync(cancellationToken);
                    return retried ? UnlinkOutcome.Revoked : UnlinkOutcome.PendingRevoke;
                }

                return wasLinked ? UnlinkOutcome.LocalOnlyUnconfirmed : UnlinkOutcome.Revoked;
            }

            if (string.IsNullOrWhiteSpace(token) || !TryParseBaseUrl(baseUrl, out var baseUri))
            {
                return settings.HasPendingRevoke
                    ? UnlinkOutcome.PendingRevoke
                    : UnlinkOutcome.LocalOnlyUnconfirmed;
            }

            // Persist PendingRevoke before calling the network so an app termination
            // or offline error never loses the ability to revoke the token later.
            // Even if SecureStorage cannot stage PendingRevoke, still attempt the
            // immediate server revocation with the in-memory token (#169).
            var staged = await TryStagePendingRevokeAsync(id, baseUri, token, cancellationToken);
            var revoked = await TryRevokeDeviceCoreAsync(baseUri, token, id, cancellationToken);
            if (revoked)
            {
                if (staged && settings.PendingRevokeDeviceId == id)
                {
                    await ClearPendingRevokeAsync(cancellationToken);
                }

                return UnlinkOutcome.Revoked;
            }

            if (staged)
            {
                appState.HasPendingRevoke = true;
                return UnlinkOutcome.PendingRevoke;
            }

            return UnlinkOutcome.LocalOnlyUnconfirmed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RetryPendingRevokeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await RetryPendingRevokeCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> RetryPendingRevokeCoreAsync(CancellationToken cancellationToken)
    {
        var deviceId = settings.PendingRevokeDeviceId;
        var baseUrl = settings.PendingRevokeCloudBaseUrl;
        if (deviceId is not { } id || !TryParseBaseUrl(baseUrl, out var baseUri))
        {
            await ClearPendingRevokeAsync(cancellationToken);
            return true;
        }

        var token = await TryReadPendingRevokeTokenAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            await ClearPendingRevokeAsync(cancellationToken);
            return true;
        }

        var revoked = await TryRevokeDeviceCoreAsync(baseUri, token, id, cancellationToken);
        if (revoked)
        {
            if (settings.PendingRevokeDeviceId == id)
            {
                await ClearPendingRevokeAsync(cancellationToken);
            }

            return true;
        }

        appState.HasPendingRevoke = true;
        return false;
    }

    private async Task<bool> TryStagePendingRevokeAsync(
        Guid deviceId,
        Uri baseUri,
        string token,
        CancellationToken cancellationToken)
    {
        try
        {
            await tokenStore.SavePendingRevokeTokenAsync(token, cancellationToken);
            settings.SetPendingRevoke(deviceId, baseUri.GetLeftPart(UriPartial.Path).TrimEnd('/'));
            appState.HasPendingRevoke = true;
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // If SecureStorage cannot write the pending slot, avoid persisting
            // incomplete metadata without a token and inform caller honestly (#169).
            settings.ClearPendingRevoke();
            appState.HasPendingRevoke = false;
            return false;
        }
    }

    private async Task ClearPendingRevokeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await tokenStore.ClearPendingRevokeTokenAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
        }

        settings.ClearPendingRevoke();
        appState.HasPendingRevoke = false;
    }

    private async Task<bool> TryRevokeDeviceCoreAsync(
        Uri cloudBaseUrl,
        string token,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        try
        {
            await api.DeleteAsync(
                $"/v1/devices/{deviceId:D}",
                cloudBaseUrl,
                token,
                cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CloudApiException ex) when (ex.StatusCode is 401 or 404)
        {
            // Only 401 (token already invalid/revoked) or 404 (device row already gone)
            // proves the token cannot access the family anymore (#169).
            // 400 / 403 leave the token active on the server and must NOT be reported as Revoked.
            return true;
        }
        catch (CloudApiException)
        {
            // 429 or 5xx: keep PendingRevoke so a later retry can retire the token.
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private async Task ClearLocalLinkAsync(CancellationToken cancellationToken)
    {
        try
        {
            await tokenStore.ClearAsync(cancellationToken);
        }
        finally
        {
            appState.CommitUnlinked();
            settings.ClearLink();
            cache.Clear();
        }
    }

    private async Task<string?> TryReadTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await tokenStore.GetTokenAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<string?> TryReadPendingRevokeTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await tokenStore.GetPendingRevokeTokenAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryParseBaseUrl(string? value, out Uri baseUrl)
    {
        baseUrl = null!;
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        baseUrl = parsed;
        return true;
    }

    private static PairingException Map(CloudApiException ex) =>
        ex.StatusCode switch
        {
            404 or 410 => new PairingException(
                "Mã ghép nối không hợp lệ hoặc đã hết hạn. Hãy nhờ máy tính tạo mã mới.",
                PairingFailure.InvalidCode),
            400 when ex.Code is "pairing_unavailable" or "invalid_pairing_code" => new PairingException(
                "Mã ghép nối không hợp lệ hoặc đã hết hạn. Hãy nhờ máy tính tạo mã mới.",
                PairingFailure.InvalidCode),
            400 when ex.Code == "invalid_time_zone" => new PairingException(
                "Múi giờ trên điện thoại không được máy chủ hỗ trợ. Hãy bật đặt múi giờ tự động rồi thử lại.",
                PairingFailure.Configuration),
            400 => new PairingException(
                string.IsNullOrWhiteSpace(ex.Message)
                    ? "Thông tin thiết bị gửi lên không hợp lệ. Vui lòng thử lại."
                    : ex.Message,
                PairingFailure.Configuration),
            429 => new PairingException(
                "Bạn đã thử quá nhiều lần. Vui lòng thử lại sau.",
                PairingFailure.RateLimited,
                ex.RetryAfter),
            _ when ex.StatusCode >= 500 => new PairingException(
                "Máy chủ cloud đang gặp sự cố. Vui lòng thử lại sau.",
                PairingFailure.Server),
            _ => new PairingException(
                string.IsNullOrWhiteSpace(ex.Message)
                    ? "Không ghép nối được. Vui lòng thử lại."
                    : ex.Message,
                PairingFailure.Server),
        };

    private static string? Truncate(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
