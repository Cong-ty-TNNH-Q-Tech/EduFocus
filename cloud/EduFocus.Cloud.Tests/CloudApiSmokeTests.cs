using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class CloudApiSmokeTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Api_boots_and_returns_coded_json_errors_without_database()
    {
        await using var factory = new CloudApiFactory(
            "Data Source=missing/edufocus.db;Mode=ReadOnly;Default Timeout=1");
        using var client = factory.CreateClient();

        var root = await client.GetAsync("/v1/");
        Assert.Equal(HttpStatusCode.OK, root.StatusCode);

        var unauthorized = await client.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        var unauthorizedBody = await unauthorized.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("unauthorized", unauthorizedBody!.Error.Code);

        var invalidClaim = await client.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest("!!!", "Parent phone", "android"));
        Assert.Equal(HttpStatusCode.Gone, invalidClaim.StatusCode);
        var invalidClaimBody = await invalidClaim.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("pairing_unavailable", invalidClaimBody!.Error.Code);
    }

    [Theory]
    [InlineData("/v1/pairing/sessions")]
    [InlineData("/v1/pairing/claim")]
    public async Task Pairing_endpoints_reject_malformed_json_and_non_json_content_types_uniformly(string path)
    {
        await using var factory = new CloudApiFactory(
            "Data Source=missing/edufocus.db;Mode=ReadOnly;Default Timeout=1");
        using var client = factory.CreateClient();

        using var textContent = new StringContent("plain text", Encoding.UTF8, "text/plain");
        var wrongType = await client.PostAsync(path, textContent);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
        var wrongTypeBody = await wrongType.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("unsupported_media_type", wrongTypeBody!.Error.Code);

        using var badJsonContent = new StringContent("{malformed", Encoding.UTF8, "application/json");
        var badJson = await client.PostAsync(path, badJsonContent);
        Assert.Equal(HttpStatusCode.BadRequest, badJson.StatusCode);
        var badJsonBody = await badJson.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("invalid_request", badJsonBody!.Error.Code);
    }

    [Fact]
    public async Task CloudApiFactory_isolates_host_environment_variables()
    {
        var previousUrl = Environment.GetEnvironmentVariable("EDUFOCUS_CLOUD_PUBLIC_URL");
        var previousMigrate = Environment.GetEnvironmentVariable("EDUFOCUS_CLOUD_AUTO_MIGRATE");
        try
        {
            Environment.SetEnvironmentVariable("EDUFOCUS_CLOUD_PUBLIC_URL", "https://leaked-host-env.invalid");
            Environment.SetEnvironmentVariable("EDUFOCUS_CLOUD_AUTO_MIGRATE", "true");

            await using var factory = new CloudApiFactory(
                "Data Source=missing/edufocus.db;Mode=ReadOnly;Default Timeout=1");
            using var _ = factory.CreateClient();

            var options = factory.Services.GetRequiredService<IOptions<CloudApiOptions>>().Value;
            Assert.Equal("https://cloud.test", options.PublicBaseUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("EDUFOCUS_CLOUD_PUBLIC_URL", previousUrl);
            Environment.SetEnvironmentVariable("EDUFOCUS_CLOUD_AUTO_MIGRATE", previousMigrate);
        }
    }

    [Theory]
    [InlineData("Cloud:PublicBaseUrl", "cloud.example.com:8080")]
    [InlineData("Cloud:PublicBaseUrl", "ftp://cloud.example.com")]
    [InlineData("Cloud:ForwardLimit", "0")]
    [InlineData("RateLimiting:PairingCreatePerHour", "0")]
    [InlineData("RateLimiting:CommandCreatePerHour", "0")]
    [InlineData("Push:MaxWebSocketConnectionsPerFamily", "0")]
    [InlineData("Push:WebSocketIdleTimeoutSeconds", "15")]
    [InlineData("Billing:LicenseSigningPrivateKeyBase64", "not-valid-32-byte-seed")]
    [InlineData("Billing:LeaseDurationDays", "0")]
    public async Task Invalid_startup_options_are_rejected_by_ValidateOnStart(string key, string value)
    {
        await using var factory = new CloudApiFactory(
            "Data Source=missing/edufocus.db;Mode=ReadOnly;Default Timeout=1",
            new Dictionary<string, string> { [key] = value });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }
}
