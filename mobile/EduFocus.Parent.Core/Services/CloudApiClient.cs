using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Protection;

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
}

public sealed class CloudApiClient(
    IHttpClientFactory httpClientFactory,
    ITokenStore tokenStore,
    AppState appState) : ICloudApiClient
{
    public const string HttpClientName = "cloud";
    private const int MaxErrorBodyLength = 300;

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

    public async Task PostAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default)
    {
        await SendAsync<object>(HttpMethod.Post, relativePath, body, authenticated, cancellationToken);
    }

    public Task<TResponse> PutAsync<TBody, TResponse>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Put, relativePath, body, authenticated, cancellationToken);

    public async Task DeleteAsync(
        string relativePath,
        bool authenticated = true,
        CancellationToken cancellationToken = default)
    {
        await SendAsync<object>(HttpMethod.Delete, relativePath, null, authenticated, cancellationToken);
    }

    public Task DeleteAsync(
        string relativePath,
        Uri cloudBaseUrl,
        string bearerToken,
        CancellationToken cancellationToken = default) =>
        SendAsync<object>(
            HttpMethod.Delete,
            relativePath,
            null,
            authenticated: true,
            cancellationToken,
            cloudBaseUrl,
            bearerToken);

    public async Task DeleteAsync<TBody>(
        string relativePath,
        TBody body,
        bool authenticated = true,
        CancellationToken cancellationToken = default)
    {
        await SendAsync<object>(HttpMethod.Delete, relativePath, body, authenticated, cancellationToken);
    }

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

    private async Task<TResponse> SendAsync<TResponse>(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        Uri? cloudBaseUrl = null,
        string? bearerToken = null)
    {
        using var request = await CreateRequestAsync(
            method,
            relativePath,
            body,
            authenticated,
            cancellationToken,
            cloudBaseUrl,
            bearerToken);
        using var response = await httpClientFactory
            .CreateClient(HttpClientName)
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateExceptionAsync(response, cancellationToken);
        }

        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
        {
            return default!;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var result = await JsonSerializer.DeserializeAsync<TResponse>(stream, ApiJson.Options, cancellationToken);
        return result!;
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        Uri? cloudBaseUrl = null,
        string? bearerToken = null)
    {
        var baseUri = cloudBaseUrl;
        if (baseUri is null)
        {
            if (string.IsNullOrWhiteSpace(appState.CloudBaseUrl)
                || !Uri.TryCreate(appState.CloudBaseUrl, UriKind.Absolute, out var appBaseUri))
            {
                throw new CloudApiException(0, "cloud_not_linked", "Máy chưa được ghép nối với cloud.");
            }

            baseUri = appBaseUri;
        }

        var request = new HttpRequestMessage(method, ResolveEndpointUri(baseUri, relativePath));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: ApiJson.Options);
        }

        if (authenticated)
        {
            var token = bearerToken ?? await tokenStore.GetTokenAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new CloudApiException(0, "missing_token", "Chưa có mã truy cập cloud. Hãy ghép nối lại.");
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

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
        CancellationToken cancellationToken)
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

        return new CloudApiException(statusCode, code, Truncate(message), traceId, RetryAfterOf(response));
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
