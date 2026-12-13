using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Family;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Cloud;

namespace EduFocus.Infrastructure.Cloud;

/// <summary>
/// HTTP adapter for the optional cloud relay (issue #86). Tokens travel only
/// in the Authorization header and never appear in logs, error messages or
/// exception text; responses are mapped to safe port models.
/// </summary>
public sealed class CloudSyncClient : ICloudSyncPort
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private const string FamilyDeletionConfirmation = "XÓA";

    private readonly HttpClient _httpClient;
    private readonly ProductInfoHeaderValue _userAgent;
    private readonly bool _allowInsecureDevelopmentEndpoints;

    public CloudSyncClient(
        HttpClient httpClient,
        string? appVersion = null,
        bool? allowInsecureDevelopmentEndpoints = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
        _allowInsecureDevelopmentEndpoints = allowInsecureDevelopmentEndpoints ??
#if DEBUG
            true;
#else
            false;
#endif

        var version = string.IsNullOrWhiteSpace(appVersion) ? "1.0.0" : appVersion.Trim();
        if (!ProductInfoHeaderValue.TryParse($"EduFocus/{version}", out var userAgent))
            userAgent = new ProductInfoHeaderValue("EduFocus", "1.0.0");
        _userAgent = userAgent;
    }

    public Task<CloudPairingSession> CreatePairingSessionAsync(
        Uri cloudBaseUrl,
        CloudPairingRequest request,
        CancellationToken cancellationToken = default) =>
        CreatePairingSessionAsync(cloudBaseUrl, request, existingDesktopToken: null, cancellationToken);

    public async Task<CloudPairingSession> CreatePairingSessionAsync(
        Uri cloudBaseUrl,
        CloudPairingRequest request,
        string? existingDesktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentNullException.ThrowIfNull(request);

        var payload = new CreatePairingSessionRequest(
            request.DesktopName,
            request.Platform,
            request.AppVersion,
            request.TimeZoneId,
            request.InstallationId);

        var dto = await SendAndReadAsync<PairingSessionResponse>(
                HttpMethod.Post,
                BuildUri(cloudBaseUrl, "v1/pairing/sessions"),
                payload,
                desktopToken: string.IsNullOrWhiteSpace(existingDesktopToken) ? null : existingDesktopToken.Trim(),
                cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(dto.DesktopToken))
        {
            throw new CloudSyncException(
                CloudErrorCodes.InvalidResponse,
                "Máy chủ cloud không trả về token thiết bị.");
        }

        return new CloudPairingSession(
            dto.SessionId,
            dto.Code,
            dto.PairingUri,
            dto.ExpiresAtUtc.UtcDateTime,
            dto.DesktopToken,
            dto.CloudBaseUrl);
    }

    public async Task<CloudPairingSessionStatus> GetPairingSessionStatusAsync(
        Uri cloudBaseUrl,
        Guid sessionId,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        var dto = await SendAndReadAsync<PairingSessionStatusResponse>(
                HttpMethod.Get,
                BuildUri(cloudBaseUrl, $"v1/pairing/sessions/{sessionId:D}"),
                body: null,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);

        var status = dto.Status switch
        {
            PairingSessionStatus.Pending => CloudPairingStatus.Pending,
            PairingSessionStatus.Claimed => CloudPairingStatus.Claimed,
            PairingSessionStatus.Expired => CloudPairingStatus.Expired,
            PairingSessionStatus.Cancelled => CloudPairingStatus.Cancelled,
            _ => throw new CloudSyncException(
                CloudErrorCodes.InvalidResponse,
                "Máy chủ cloud trả về trạng thái ghép nối không hợp lệ."),
        };

        return new CloudPairingSessionStatus(
            dto.SessionId,
            status,
            dto.ExpiresAtUtc.UtcDateTime,
            dto.ClaimedAtUtc?.UtcDateTime,
            dto.MobileDeviceName,
            dto.MobileDeviceId);
    }

    public async Task<CloudRemoteLinkStatus> GetLinkStatusAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        var dto = await SendAndReadAsync<LinkStatusResponse>(
                HttpMethod.Get,
                BuildUri(cloudBaseUrl, "v1/link/status"),
                body: null,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);

        return new CloudRemoteLinkStatus(
            dto.Linked,
            dto.FamilyId,
            dto.DeviceId,
            dto.TimeZoneId,
            dto.LinkedAtUtc?.UtcDateTime,
            dto.LastSyncAtUtc?.UtcDateTime,
            dto.PendingSyncEvents,
            dto.Devices
                .Select(device => new CloudRemoteDevice(
                    device.Id,
                    device.Kind,
                    device.Name,
                    device.Platform,
                    device.CreatedAtUtc.UtcDateTime,
                    device.LastSeenAtUtc?.UtcDateTime,
                    device.RevokedAtUtc is not null))
                .ToList());
    }

    public async Task<CloudSyncBatchResult> SendEventsAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        IReadOnlyList<CloudSyncEvent> events,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
            throw new ArgumentException("At least one event is required.", nameof(events));

        var batch = new SyncBatchRequest(events
            .Select(item => new SyncEventDto(
                item.ClientEventId,
                MapEventType(item.Type),
                item.OccurredAtUtc,
                item.Payload))
            .ToList());

        var dto = await SendAndReadAsync<SyncBatchResponse>(
                HttpMethod.Post,
                BuildUri(cloudBaseUrl, "v1/sync/events"),
                batch,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);

        var results = dto.Results
            .Select(result => new CloudSyncEventResult(
                result.ClientEventId,
                result.Status switch
                {
                    SyncEventResultStatus.Applied => CloudEventOutcome.Applied,
                    SyncEventResultStatus.Duplicate => CloudEventOutcome.Duplicate,
                    SyncEventResultStatus.Rejected => CloudEventOutcome.Rejected,
                    _ => throw new CloudSyncException(
                        CloudErrorCodes.InvalidResponse,
                        "Máy chủ cloud trả về kết quả đồng bộ không hợp lệ."),
                },
                result.Code,
                result.Message))
            .ToList();

        return new CloudSyncBatchResult(results, dto.ServerTimeUtc);
    }

    public async Task RevokeDeviceAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);
        if (deviceId == Guid.Empty)
            throw new ArgumentException("Device id is required.", nameof(deviceId));

        await SendAndReadOperationAsync(
                HttpMethod.Delete,
                BuildUri(cloudBaseUrl, $"v1/devices/{deviceId:D}"),
                body: null,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RevokeCurrentDeviceAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        await SendAndReadOperationAsync(
                HttpMethod.Delete,
                BuildUri(cloudBaseUrl, "v1/devices/self"),
                body: null,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task DeleteFamilyAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        await SendAndReadOperationAsync(
                HttpMethod.Delete,
                BuildUri(cloudBaseUrl, "v1/family"),
                new DeleteFamilyRequest(FamilyDeletionConfirmation),
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<CloudRemoteCommand?> PollPendingCommandAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        int waitSeconds,
        CancellationToken cancellationToken = default) =>
        PollPendingCommandAsync(cloudBaseUrl, desktopToken, waitSeconds, CloudCommandPollFilter.All, cancellationToken);

    public async Task<CloudRemoteCommand?> PollPendingCommandAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        int waitSeconds,
        CloudCommandPollFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        var clampedWait = Math.Clamp(waitSeconds, 0, 25);
        var timeout = TimeSpan.FromSeconds(Math.Max(15, clampedWait + 15));
        var relativePath = filter switch
        {
            CloudCommandPollFilter.ProtectionOnly => $"v1/commands/pending?wait={clampedWait}&kind=protection",
            CloudCommandPollFilter.SnapshotOnly => $"v1/commands/pending?wait={clampedWait}&kind=snapshot",
            _ => $"v1/commands/pending?wait={clampedWait}",
        };
        var dto = await SendAndReadOptionalAsync<CommandDto>(
                HttpMethod.Get,
                BuildUri(cloudBaseUrl, relativePath),
                body: null,
                desktopToken,
                timeout,
                cancellationToken)
            .ConfigureAwait(false);

        if (dto is null)
            return null;

        var kind = dto.Kind switch
        {
            RemoteCommandKind.EnableProtection => CloudRemoteCommandKind.EnableProtection,
            RemoteCommandKind.DisableProtection => CloudRemoteCommandKind.DisableProtection,
            RemoteCommandKind.CaptureSnapshot => CloudRemoteCommandKind.CaptureSnapshot,
            _ => throw InvalidResponse(),
        };

        DesktopSnapshotMode? snapshotMode = dto.SnapshotMode switch
        {
            SnapshotCaptureMode.Screen => DesktopSnapshotMode.Screen,
            SnapshotCaptureMode.Webcam => DesktopSnapshotMode.Webcam,
            SnapshotCaptureMode.Both => DesktopSnapshotMode.Both,
            _ => null,
        };

        return new CloudRemoteCommand(
            dto.Id,
            dto.TargetDeviceId,
            dto.RequestedByDeviceId,
            kind,
            dto.CreatedAtUtc,
            dto.ExpiresAtUtc,
            dto.ServerTimeUtc,
            snapshotMode);
    }

    public async Task ReportCommandResultAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid commandId,
        CloudRemoteCommandResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);
        ArgumentNullException.ThrowIfNull(result);
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(commandId));

        var outcome = result.Status switch
        {
            CloudRemoteCommandOutcome.Succeeded => RemoteCommandOutcome.Succeeded,
            CloudRemoteCommandOutcome.Expired => RemoteCommandOutcome.Expired,
            _ => RemoteCommandOutcome.Failed,
        };

        var payload = new ReportCommandResultRequest(outcome, result.Code, result.Message);
        _ = await SendAndReadAsync<CommandDto>(
                HttpMethod.Post,
                BuildUri(cloudBaseUrl, $"v1/commands/{commandId:D}/result"),
                payload,
                desktopToken,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<CloudLicenseLeaseDto?> FetchLicenseLeaseAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        var dto = await SendAndReadOptionalAsync<LicenseLeaseResponseDto>(
                HttpMethod.Get,
                BuildUri(cloudBaseUrl, "v1/license/lease"),
                body: null,
                desktopToken,
                RequestTimeout,
                cancellationToken)
            .ConfigureAwait(false);

        if (dto is null || string.IsNullOrWhiteSpace(dto.SignedToken) || dto.Payload is null)
            return null;

        return new CloudLicenseLeaseDto(
            dto.SignedToken,
            new VerifiedLicensePayload(
                dto.Payload.Version,
                dto.Payload.FamilyId,
                dto.Payload.DesktopDeviceId,
                dto.Payload.PlanCode,
                dto.Payload.SchoolOrganizationName,
                dto.Payload.Entitlements,
                dto.Payload.IssuedAtUnixSeconds,
                dto.Payload.SubscriptionExpiresUnixSeconds,
                dto.Payload.LeaseExpiresUnixSeconds,
                dto.Payload.GraceExpiresUnixSeconds),
            dto.ServerTimeUtc);
    }

    public async Task<IReadOnlyList<CloudRemoteSnapshotKey>> GetFamilySnapshotKeysAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);

        var dto = await SendAndReadOptionalAsync<DeviceSnapshotKeysResponse>(
                HttpMethod.Get,
                BuildUri(cloudBaseUrl, "v1/devices/snapshot-keys"),
                body: null,
                desktopToken,
                RequestTimeout,
                cancellationToken)
            .ConfigureAwait(false);

        if (dto?.Devices is null || dto.Devices.Count == 0)
            return [];

        return dto.Devices
            .Select(d => new CloudRemoteSnapshotKey(
                d.DeviceId,
                d.DisplayName,
                d.Platform,
                d.PublicKeyBase64,
                d.KeyFingerprintSha256,
                d.UpdatedAtUtc.UtcDateTime))
            .ToList();
    }

    public async Task UploadEncryptedSnapshotAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid commandId,
        byte[] encryptedEnvelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(desktopToken);
        ArgumentNullException.ThrowIfNull(encryptedEnvelope);
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(commandId));
        if (encryptedEnvelope.Length < SnapshotEnvelopeCrypto.MinEnvelopeBytes
            || encryptedEnvelope.Length > SnapshotEnvelopeCrypto.MaxEnvelopeBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(encryptedEnvelope),
                "Snapshot envelope length must be within valid E2EE bounds (62B..512KB).");
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            BuildUri(cloudBaseUrl, $"v1/snapshots/{commandId:D}/blob"));
        request.Headers.UserAgent.Add(_userAgent);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", desktopToken);
        var content = new ByteArrayContent(encryptedEnvelope);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content = content;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(RequestTimeout);

        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            _ = await ReadAsync<SnapshotUploadResponseDto>(response, timeoutCts.Token, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CloudSyncException(
                CloudErrorCodes.Timeout,
                "Máy chủ cloud không phản hồi kịp khi tải lên bản chụp đã mã hóa.",
                isNetworkError: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new CloudSyncException(
                CloudErrorCodes.Network,
                "Không kết nối được tới máy chủ cloud khi tải lên bản chụp đã mã hóa.",
                isNetworkError: true);
        }
    }

    private async Task<T> SendAndReadAsync<T>(
        HttpMethod method,
        Uri uri,
        object? body,
        string? desktopToken,
        CancellationToken cancellationToken)
        where T : class =>
        (await SendAndReadOptionalAsync<T>(
                method,
                uri,
                body,
                desktopToken,
                RequestTimeout,
                cancellationToken)
            .ConfigureAwait(false))
        ?? throw InvalidResponse();

    private async Task<T?> SendAndReadOptionalAsync<T>(
        HttpMethod method,
        Uri uri,
        object? body,
        string? desktopToken,
        TimeSpan timeout,
        CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, uri);

        request.Headers.UserAgent.Add(_userAgent);
        if (!string.IsNullOrEmpty(desktopToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", desktopToken);

        if (body is not null)
            request.Content = JsonContent.Create(body, options: ApiJson.Options);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NoContent)
                return null;

            return await ReadAsync<T>(response, timeoutCts.Token, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CloudSyncException(
                CloudErrorCodes.Timeout,
                "Máy chủ cloud không phản hồi kịp. Hãy kiểm tra kết nối và thử lại.",
                isNetworkError: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new CloudSyncException(
                CloudErrorCodes.Network,
                "Không kết nối được tới máy chủ cloud. Hãy kiểm tra kết nối mạng.",
                isNetworkError: true);
        }
    }

    private static async Task<T> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken timeoutToken,
        CancellationToken callerCancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw await CreateErrorAsync(response, timeoutToken, callerCancellationToken).ConfigureAwait(false);

        try
        {
            var payload = await response.Content
                .ReadFromJsonAsync<T>(ApiJson.Options, timeoutToken)
                .ConfigureAwait(false);

            return payload ?? throw InvalidResponse();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw InvalidResponse();
        }
    }

    private async Task SendAndReadOperationAsync(
        HttpMethod method,
        Uri uri,
        object? body,
        string? desktopToken,
        CancellationToken cancellationToken)
    {
        var result = await SendAndReadAsync<OperationResponse>(method, uri, body, desktopToken, cancellationToken)
            .ConfigureAwait(false);
        if (!result.Success)
            throw InvalidResponse();
    }

    private static async Task<CloudSyncException> CreateErrorAsync(
        HttpResponseMessage response,
        CancellationToken timeoutToken,
        CancellationToken callerCancellationToken)
    {
        var statusCode = (int)response.StatusCode;

        var code = statusCode switch
        {
            401 or 403 => CloudErrorCodes.Unauthorized,
            404 => CloudErrorCodes.NotFound,
            408 => CloudErrorCodes.Timeout,
            429 => CloudErrorCodes.RateLimited,
            >= 500 => CloudErrorCodes.ServerError,
            _ => CloudErrorCodes.RequestFailed,
        };

        var message = statusCode switch
        {
            401 or 403 => "Máy chủ cloud từ chối token của thiết bị này.",
            404 => "Máy chủ cloud không tìm thấy dữ liệu liên kết.",
            429 => "Máy chủ cloud đang giới hạn tần suất. Sẽ tự thử lại sau.",
            >= 500 => "Máy chủ cloud đang gặp sự cố. Hãy thử lại sau.",
            _ => "Yêu cầu tới máy chủ cloud không hợp lệ.",
        };

        TimeSpan? retryAfter = null;
        if (statusCode == 429)
        {
            var header = response.Headers.RetryAfter;
            if (header?.Delta is { } delta && delta > TimeSpan.Zero)
                retryAfter = delta > CloudSyncWorker.MaxBackoff ? CloudSyncWorker.MaxBackoff : delta;
            else if (header?.Date is { } date)
            {
                var until = date - DateTimeOffset.UtcNow;
                if (until > TimeSpan.Zero)
                    retryAfter = until > CloudSyncWorker.MaxBackoff ? CloudSyncWorker.MaxBackoff : until;
            }
        }

        try
        {
            var error = await response.Content
                .ReadFromJsonAsync<ApiErrorResponse>(ApiJson.Options, timeoutToken)
                .ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(error?.Error?.Code))
                code = error.Error.Code.Trim();

            if (statusCode < 500 && statusCode != 429 && !string.IsNullOrWhiteSpace(error?.Error?.Message))
                message = error.Error.Message.Trim();
        }
        catch (OperationCanceledException) when (callerCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or HttpRequestException or IOException or OperationCanceledException)
        {
        }

        return new CloudSyncException(code, message, isNetworkError: false, statusCode: statusCode, retryAfter);
    }

    private static CloudSyncException InvalidResponse() =>
        new(
            CloudErrorCodes.InvalidResponse,
            "Máy chủ cloud trả về dữ liệu không hợp lệ.");

    private static SyncEventType MapEventType(string type) => type switch
    {
        CloudEventTypes.DailySummary => SyncEventType.DailySummary,
        CloudEventTypes.AttentionAlert => SyncEventType.AttentionAlert,
        CloudEventTypes.ProtectionOff => SyncEventType.ProtectionOff,
        CloudEventTypes.SecurityAlert => SyncEventType.SecurityAlert,
        CloudEventTypes.BlockedAttempt => SyncEventType.BlockedAttempt,
        CloudEventTypes.ActivityEvent => SyncEventType.ActivityEvent,
        CloudEventTypes.SessionActivityReport => SyncEventType.SessionActivityReport,
        CloudEventTypes.ProtectionState => SyncEventType.ProtectionState,
        _ => throw new ArgumentException("Unsupported cloud event type.", nameof(type)),
    };

    public Uri BuildUri(Uri cloudBaseUrl, string relativePath)
    {
        if (!cloudBaseUrl.IsAbsoluteUri
            || !string.IsNullOrEmpty(cloudBaseUrl.UserInfo)
            || !string.IsNullOrEmpty(cloudBaseUrl.Query)
            || !string.IsNullOrEmpty(cloudBaseUrl.Fragment)
            || !IsAllowedCloudEndpoint(cloudBaseUrl, _allowInsecureDevelopmentEndpoints))
        {
            throw new CloudSyncException(
                CloudErrorCodes.RequestFailed,
                "Địa chỉ máy chủ cloud không hợp lệ hoặc không hỗ trợ HTTPS.");
        }

        var root = new Uri(cloudBaseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/", UriKind.Absolute);
        return new Uri(root, relativePath.TrimStart('/'));
    }

    internal static bool IsAllowedCloudEndpoint(Uri uri, bool allowInsecureDevelopmentEndpoints)
    {
        if (uri.Scheme == Uri.UriSchemeHttps)
            return true;

        if (uri.Scheme != Uri.UriSchemeHttp || !allowInsecureDevelopmentEndpoints)
            return false;

        var host = uri.DnsSafeHost;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IPAddress.TryParse(host, out var address))
            return false;

        if (IPAddress.IsLoopback(address))
            return true;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168);
        }

        return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
    }
}
