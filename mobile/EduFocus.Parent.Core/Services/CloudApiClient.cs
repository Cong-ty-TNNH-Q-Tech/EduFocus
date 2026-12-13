using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Snapshots;

namespace EduFocus.Parent.Core.Services;

public interface ICloudApiClient
{
    Task<TResponse> GetAsync<TResponse>(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    Task<TResponse> PostAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    Task<TResponse> PostAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        Uri cloudBaseUrl,
        bool authenticated = false,
        CancellationToken cancellationToken = default);

    Task PostAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    Task<TResponse> PutAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes a device against an explicit server with an explicit bearer
    /// token, so a replaced link's token can be retired after the new link is
    /// already stored.
    /// </summary>
    Task DeleteAsync(
        string relativePath,
        Uri cloudBaseUrl,
        string bearerToken,
        CancellationToken cancellationToken = default);

    Task DeleteAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default);

    Task<ProtectionStateDto> GetProtectionStateAsync(
        Guid? deviceId = null,
        CancellationToken cancellationToken = default) =>
        GetAsync<ProtectionStateDto>(
            deviceId is { } id && id != Guid.Empty
                ? $"/v1/protection/state?deviceId={id:D}"
                : "/v1/protection/state",
            cancellationToken: cancellationToken);

    Task<CommandDto> CreateCommandAsync(
        CreateCommandRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<CreateCommandRequest, CommandDto>(
            "/v1/commands",
            request,
            cancellationToken: cancellationToken);

    Task<CommandDto> GetCommandAsync(
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        GetAsync<CommandDto>(
            $"/v1/commands/{commandId:D}",
            cancellationToken: cancellationToken);

    Task<SubscriptionPlansResponseDto> GetBillingPlansAsync(
        CancellationToken cancellationToken = default) =>
        GetAsync<SubscriptionPlansResponseDto>(
            "/v1/billing/plans",
            authenticated: false,
            cancellationToken: cancellationToken);

    Task<FamilySubscriptionStatusDto> GetSubscriptionStatusAsync(
        CancellationToken cancellationToken = default) =>
        GetAsync<FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            cancellationToken: cancellationToken);

    Task<CheckoutSessionDto> CreateCheckoutAsync(
        CreateCheckoutRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<CreateCheckoutRequest, CheckoutSessionDto>(
            "/v1/billing/checkout",
            request,
            cancellationToken: cancellationToken);

    Task<BillingActivationResultDto> CompleteSandboxCheckoutAsync(
        SandboxCompleteCheckoutRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<SandboxCompleteCheckoutRequest, BillingActivationResultDto>(
            "/v1/billing/sandbox/complete",
            request,
            cancellationToken: cancellationToken);

    Task<RedeemVoucherResponse> RedeemSchoolVoucherAsync(
        RedeemVoucherRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<RedeemVoucherRequest, RedeemVoucherResponse>(
            "/v1/billing/redeem-voucher",
            request,
            cancellationToken: cancellationToken);

    Task<byte[]> GetBinaryAsync(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Array.Empty<byte>());

    Task<DeviceSnapshotKeyDto> RegisterSnapshotKeyAsync(
        RegisterSnapshotKeyRequest request,
        CancellationToken cancellationToken = default) =>
        PutAsync<RegisterSnapshotKeyRequest, DeviceSnapshotKeyDto>(
            "/v1/devices/me/snapshot-key",
            request,
            cancellationToken: cancellationToken);

    Task<byte[]> DownloadSnapshotCiphertextAsync(
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        GetBinaryAsync(
            $"/v1/snapshots/{commandId:D}/blob",
            cancellationToken: cancellationToken);
}

public sealed class CloudApiClient(
    IHttpClientFactory httpClientFactory,
    ITokenStore tokenStore,
    AppState appState,
    TimeSpan? requestTimeout = null) : ICloudApiClient
{
    public const string HttpClientName = "cloud";
    public static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(15);
    private const int MaxErrorBodyLength = 300;
    private readonly TimeSpan _requestTimeout =
        requestTimeout is { } custom && custom > TimeSpan.Zero
            ? custom
            : DefaultRequestTimeout;

    public Task<TResponse> GetAsync<TResponse>(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Get, relativePath, null, authenticated, cancellationToken);

    public Task<TResponse> PostAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Post, relativePath, body, authenticated, cancellationToken);

    public Task<TResponse> PostAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        Uri cloudBaseUrl,
        bool authenticated = false,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Post, relativePath, body, authenticated, cancellationToken, cloudBaseUrl);

    public Task PostAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(HttpMethod.Post, relativePath, body, authenticated, cancellationToken);

    public Task<TResponse> PutAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Put, relativePath, body, authenticated, cancellationToken);

    public Task DeleteAsync(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(HttpMethod.Delete, relativePath, null, authenticated, cancellationToken);

    public Task DeleteAsync(
        string relativePath,
        Uri cloudBaseUrl,
        string bearerToken,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(
            HttpMethod.Delete,
            relativePath,
            null,
            authenticated: true,
            cancellationToken,
            cloudBaseUrl,
            bearerToken);

    public Task DeleteAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(HttpMethod.Delete, relativePath, body, authenticated, cancellationToken);

    public Task<ProtectionStateDto> GetProtectionStateAsync(
        Guid? deviceId = null,
        CancellationToken cancellationToken = default)
    {
        if (deviceId == Guid.Empty)
            throw new ArgumentException("DeviceId must not be empty when specified.", nameof(deviceId));

        var path = deviceId is { } id
            ? $"/v1/protection/state?deviceId={id:D}"
            : "/v1/protection/state";
        return GetAsync<ProtectionStateDto>(path, cancellationToken: cancellationToken);
    }

    public Task<CommandDto> CreateCommandAsync(
        CreateCommandRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PostAsync<CreateCommandRequest, CommandDto>(
            "/v1/commands",
            request,
            cancellationToken: cancellationToken);
    }

    public Task<CommandDto> GetCommandAsync(
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(commandId));

        return GetAsync<CommandDto>(
            $"/v1/commands/{commandId:D}",
            cancellationToken: cancellationToken);
    }

    public Task<byte[]> DownloadSnapshotCiphertextAsync(
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(commandId));

        return GetBinaryAsync(
            $"/v1/snapshots/{commandId:D}/blob",
            authenticated: true,
            cancellationToken);
    }

    public async Task<byte[]> GetBinaryAsync(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        var effectiveTimeout = client.Timeout > TimeSpan.Zero && client.Timeout < _requestTimeout
            ? client.Timeout
            : _requestTimeout;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(effectiveTimeout);
        var effectiveToken = timeoutCts.Token;

        try
        {
            var prepared = await CreateRequestAsync(
                HttpMethod.Get,
                relativePath,
                body: null,
                authenticated,
                effectiveToken);
            using var request = prepared.Request;
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken);

            if (!response.IsSuccessStatusCode)
            {
                throw await CreateExceptionAsync(response, effectiveToken, prepared.ObservedGeneration);
            }

            if (response.Content.Headers.ContentLength is { } contentLen
                && contentLen > SnapshotEnvelopeCrypto.MaxEnvelopeBytes)
            {
                throw new CloudApiException(
                    (int)response.StatusCode,
                    "snapshot_payload_too_large",
                    "Dữ liệu ảnh mã hóa vượt quá giới hạn an toàn 512 KB.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(effectiveToken);
            using var memory = new MemoryStream();
            var chunk = new byte[16 * 1024];
            var totalRead = 0;
            while (true)
            {
                var read = await stream.ReadAsync(chunk, effectiveToken);
                if (read == 0)
                    break;

                totalRead += read;
                if (totalRead > SnapshotEnvelopeCrypto.MaxEnvelopeBytes)
                {
                    throw new CloudApiException(
                        (int)response.StatusCode,
                        "snapshot_payload_too_large",
                        "Dữ liệu ảnh mã hóa vượt quá giới hạn an toàn 512 KB.");
                }

                memory.Write(chunk, 0, read);
            }

            return memory.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            throw new TaskCanceledException(
                "Kết nối cloud quá thời gian chờ.",
                new TimeoutException($"Cloud request exceeded {effectiveTimeout.TotalSeconds:0.#}s."));
        }
    }

    private async Task<TResponse> SendAsync<TResponse>(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        Uri? cloudBaseUrl = null,
        string? bearerToken = null)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        var effectiveTimeout = client.Timeout > TimeSpan.Zero && client.Timeout < _requestTimeout
            ? client.Timeout
            : _requestTimeout;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(effectiveTimeout);
        var effectiveToken = timeoutCts.Token;

        try
        {
            var prepared = await CreateRequestAsync(
                method,
                relativePath,
                body,
                authenticated,
                effectiveToken,
                cloudBaseUrl,
                bearerToken);
            using var request = prepared.Request;
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken);

            if (!response.IsSuccessStatusCode)
            {
                throw await CreateExceptionAsync(response, effectiveToken, prepared.ObservedGeneration);
            }

            if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            {
                throw new CloudApiException(
                    (int)response.StatusCode,
                    "invalid_json",
                    "Cloud trả về dữ liệu trống hoặc không hợp lệ. Vui lòng thử lại.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(effectiveToken);
            try
            {
                var result = await JsonSerializer.DeserializeAsync<TResponse>(stream, ApiJson.Options, effectiveToken);
                if (result is null)
                {
                    throw new CloudApiException(
                        (int)response.StatusCode,
                        "invalid_json",
                        "Cloud trả về dữ liệu trống hoặc không hợp lệ. Vui lòng thử lại.");
                }

                return result;
            }
            catch (JsonException)
            {
                throw new CloudApiException(
                    (int)response.StatusCode,
                    "invalid_json",
                    "Cloud trả về dữ liệu không đúng định dạng. Vui lòng thử lại.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            throw new TaskCanceledException(
                "Kết nối cloud quá thời gian chờ.",
                new TimeoutException($"Cloud request exceeded {effectiveTimeout.TotalSeconds:0.#}s."));
        }
    }

    private async Task SendNoContentAsync(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        Uri? cloudBaseUrl = null,
        string? bearerToken = null)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        var effectiveTimeout = client.Timeout > TimeSpan.Zero && client.Timeout < _requestTimeout
            ? client.Timeout
            : _requestTimeout;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(effectiveTimeout);
        var effectiveToken = timeoutCts.Token;

        try
        {
            var prepared = await CreateRequestAsync(
                method,
                relativePath,
                body,
                authenticated,
                effectiveToken,
                cloudBaseUrl,
                bearerToken);
            using var request = prepared.Request;
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken);

            if (!response.IsSuccessStatusCode)
            {
                throw await CreateExceptionAsync(response, effectiveToken, prepared.ObservedGeneration);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            throw new TaskCanceledException(
                "Kết nối cloud quá thời gian chờ.",
                new TimeoutException($"Cloud request exceeded {effectiveTimeout.TotalSeconds:0.#}s."));
        }
    }

    private async Task<PreparedRequest> CreateRequestAsync(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        Uri? cloudBaseUrl = null,
        string? bearerToken = null)
    {
        var baseUri = cloudBaseUrl;
        string? snapshotBaseUrl = null;
        long? observedGeneration = null;

        if (baseUri is null)
        {
            var snapshot = appState.GetLinkSnapshot();
            if (authenticated && snapshot.IsTransitioning)
            {
                throw new CloudApiException(
                    0,
                    "link_transitioning",
                    "Đang chuyển đổi liên kết máy chủ. Vui lòng thử lại.");
            }

            if (string.IsNullOrWhiteSpace(snapshot.CloudBaseUrl)
                || !Uri.TryCreate(snapshot.CloudBaseUrl, UriKind.Absolute, out var appBaseUri))
            {
                throw new CloudApiException(0, "cloud_not_linked", "Máy chưa được ghép nối với cloud.");
            }

            baseUri = appBaseUri;
            snapshotBaseUrl = snapshot.CloudBaseUrl;
            if (authenticated && bearerToken is null)
            {
                observedGeneration = snapshot.LinkGeneration;
            }
        }
        else if (authenticated && bearerToken is null)
        {
            observedGeneration = appState.LinkGeneration;
        }

        var request = new HttpRequestMessage(method, ResolveEndpointUri(baseUri, relativePath));
        try
        {
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: ApiJson.Options);
            }

            if (authenticated)
            {
                var token = bearerToken ?? await tokenStore.GetTokenAsync(cancellationToken);
                if (cloudBaseUrl is null && bearerToken is null)
                {
                    var postTokenSnapshot = appState.GetLinkSnapshot();
                    if (postTokenSnapshot.IsTransitioning
                        || postTokenSnapshot.LinkGeneration != observedGeneration
                        || !string.Equals(postTokenSnapshot.CloudBaseUrl, snapshotBaseUrl, StringComparison.Ordinal))
                    {
                        throw new CloudApiException(
                            0,
                            "link_transitioning",
                            "Đang chuyển đổi liên kết máy chủ. Vui lòng thử lại.");
                    }
                }

                if (string.IsNullOrWhiteSpace(token))
                {
                    throw new CloudApiException(
                        0,
                        "missing_token",
                        "Chưa có mã truy cập cloud. Hãy ghép nối lại.",
                        linkGeneration: observedGeneration);
                }

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return new PreparedRequest(request, observedGeneration);
        }
        catch
        {
            request.Dispose();
            throw;
        }
    }

    private readonly record struct PreparedRequest(HttpRequestMessage Request, long? ObservedGeneration);

    public static Uri ResolveEndpointUri(Uri baseUri, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        if (!baseUri.IsAbsoluteUri)
            throw new ArgumentException("Base URI must be absolute.", nameof(baseUri));

        var normalizedBase = new Uri(baseUri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/", UriKind.Absolute);
        return new Uri(normalizedBase, relativePath.TrimStart('/'));
    }

    private static async Task<CloudApiException> CreateExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        long? observedGeneration = null)
    {
        var statusCode = (int)response.StatusCode;
        string code = $"http_{statusCode}";
        string message = "Không kết nối được cloud. Vui lòng thử lại.";
        string? traceId = null;

        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(body))
            {
                var envelope = JsonSerializer.Deserialize<ApiErrorResponse>(body, ApiJson.Options);
                if (envelope?.Error is { } error && !string.IsNullOrWhiteSpace(error.Code))
                {
                    code = error.Code;
                    if (!string.IsNullOrWhiteSpace(error.Message))
                        message = error.Message;
                    traceId = error.TraceId;
                }
                else
                {
                    var problem = JsonSerializer.Deserialize<ProblemDetailsBody>(body, ApiJson.Options);
                    if (!string.IsNullOrWhiteSpace(problem?.Detail) || !string.IsNullOrWhiteSpace(problem?.Title))
                    {
                        message = problem.Detail ?? problem.Title!;
                        traceId = problem.TraceId;
                    }
                }
            }
        }
        catch (JsonException)
        {
            message = "Cloud trả về lỗi không đọc được. Vui lòng thử lại.";
        }

        return new CloudApiException(
            statusCode,
            code,
            Truncate(message),
            traceId,
            RetryAfterOf(response),
            linkGeneration: observedGeneration);
    }

    private static TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta && delta > TimeSpan.Zero)
            return delta;

        if (retryAfter?.Date is { } date)
        {
            var delay = date - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero)
                return delay;
        }

        return null;
    }

    private static string Truncate(string value) =>
        value.Length <= MaxErrorBodyLength ? value : value[..MaxErrorBodyLength];

    private sealed record ProblemDetailsBody(string? Title, string? Detail, int? Status, string? TraceId);
}
