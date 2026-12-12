using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Pairing;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Tests.Billing;

[Collection("CloudDatabase")]
public sealed class BillingCheckoutAndWebhookTests
{
    private const string WebhookSecret = "test-payos-hmac-secret-2026-edufocus";
    private const string GooglePlaySecret = "test-gplay-hmac-secret-2026-edufocus";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Checkout_webhook_parallel_idempotency_cumulative_early_renewal_and_wss_push()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PayOsWebhookSecret"] = WebhookSecret,
                ["Billing:TrialDays"] = "0",
                ["Push:WebSocketEnabled"] = "true",
            });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, familyId) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        // Connect a real WSS client to /v1/push/stream to observe instant subscription_updated push!
        var wsClient = factory.Server.CreateWebSocketClient();
        wsClient.ConfigureRequest = req => req.Headers.Authorization = $"Bearer {mobileToken}";
        using var socket = await wsClient.ConnectAsync(new Uri("ws://localhost/v1/push/stream"), CancellationToken.None);

        // 1. Create monthly VietQR checkout
        var checkoutResp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
            Json);
        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkout = await checkoutResp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json);
        Assert.NotNull(checkout);
        Assert.True(checkout!.OrderCode > 0);
        Assert.Equal(49000, checkout.AmountVnd);
        Assert.StartsWith("000201010212", checkout.QrPayload);
        Assert.Contains("A000000727", checkout.QrPayload);
        Assert.True(checkout.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(10));

        // 2. Fire 5 identical webhook deliveries concurrently -> MUST activate and extend period ONCE!
        var paidAt1 = DateTimeOffset.UtcNow;
        var webhookBody1 = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "payos-tx-parallel-1", 49000, "PAID", paidAt1),
            Json);
        var sig1 = ComputeHexHmac(WebhookSecret, webhookBody1);

        var parallelTasks = Enumerable.Range(0, 5)
            .Select(_ => PostSignedWebhookAsync(factory, webhookBody1, sig1))
            .ToArray();
        var responses = await Task.WhenAll(parallelTasks);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var results = new List<BillingActivationResultDto>();
        foreach (var resp in responses)
        {
            var dto = await resp.Content.ReadFromJsonAsync<BillingActivationResultDto>(Json);
            results.Add(dto!);
            resp.Dispose();
        }

        Assert.Equal(1, results.Count(r => r.Activated));
        Assert.Equal(4, results.Count(r => r.Duplicate));

        // Verify WSS received subscription_updated immediately
        var wsBuffer = new byte[2048];
        using var wsTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var wsReceived = await socket.ReceiveAsync(wsBuffer, wsTimeout.Token);
        var wsJson = Encoding.UTF8.GetString(wsBuffer, 0, wsReceived.Count);
        Assert.Contains("subscription_updated", wsJson);
        Assert.Contains(SubscriptionPlanCodes.B2CFamilyMonthly, wsJson);

        var afterFirst = await mobile.GetFromJsonAsync<FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.Equal(SubscriptionStatusCode.Active, afterFirst!.Status);
        var firstPeriodEnd = afterFirst.CurrentPeriodEndUtc!.Value;
        Assert.InRange((firstPeriodEnd - paidAt1).TotalDays, 28, 32);

        // 3. Early renewal: buy Yearly plan while Monthly still has ~30 days left -> adds 1 full year onto firstPeriodEnd!
        var checkout2Resp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyYearly),
            Json);
        var checkout2 = await checkout2Resp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json);

        var webhookBody2 = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout2!.OrderCode, "payos-tx-renewal-2", 399000, "PAID", paidAt1.AddMinutes(1)),
            Json);
        using var renewalResp = await PostSignedWebhookAsync(factory, webhookBody2, ComputeHexHmac(WebhookSecret, webhookBody2));
        Assert.Equal(HttpStatusCode.OK, renewalResp.StatusCode);

        var afterRenewal = await mobile.GetFromJsonAsync<FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.Equal(SubscriptionPlanCodes.B2CFamilyYearly, afterRenewal!.PlanCode);
        Assert.Equal(firstPeriodEnd.AddYears(1), afterRenewal.CurrentPeriodEndUtc!.Value);
    }

    [Fact]
    public async Task Rejects_invalid_hmac_signature_and_amount_mismatch_with_audit_logs_and_verifies_google_play()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PayOsWebhookSecret"] = WebhookSecret,
                ["Billing:GooglePlayVerificationSecret"] = GooglePlaySecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, familyId) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var checkoutResp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
            Json);
        var checkout = await checkoutResp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json);

        // 1. Invalid HMAC signature -> 401 + CloudAuditLog
        var bodyValidAmount = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout!.OrderCode, "tx-bad-sig", 49000),
            Json);
        using var badSigResp = await PostSignedWebhookAsync(factory, bodyValidAmount, new string('f', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, badSigResp.StatusCode);

        // 2. Valid HMAC signature but wrong paid amount (e.g. 1000 VND instead of 49000 VND) -> 400 + CloudAuditLog
        var bodyWrongAmount = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "tx-wrong-amt", 1000),
            Json);
        using var wrongAmtResp = await PostSignedWebhookAsync(
            factory,
            bodyWrongAmount,
            ComputeHexHmac(WebhookSecret, bodyWrongAmount));
        Assert.Equal(HttpStatusCode.BadRequest, wrongAmtResp.StatusCode);

        await using (var db = TestDatabase.CreateContext())
        {
            Assert.True(await db.CloudAuditLogs.AnyAsync(a => a.Action == "BillingWebhookInvalidSignature"));
            Assert.True(await db.CloudAuditLogs.AnyAsync(a => a.Action == "BillingWebhookAmountMismatch"));
        }

        // 3. Google Play purchase verification bound to SHA256(familyId)
        var obfuscatedAccount = GooglePlayBillingVerifier.ComputeObfuscatedAccountId(familyId);
        var canonical = Encoding.UTF8.GetBytes(
            $"{SubscriptionPlanCodes.B2CFamilyMonthly}|GPA.1234-5678|gplay-token-abc|{obfuscatedAccount}");
        var gplaySig = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(GooglePlaySecret), canonical));

        var gplayResp = await mobile.PostAsJsonAsync(
            "/v1/billing/google-play/verify",
            new GooglePlayVerifyRequest(
                SubscriptionPlanCodes.B2CFamilyMonthly,
                "gplay-token-abc",
                "GPA.1234-5678",
                obfuscatedAccount,
                gplaySig),
            Json);
        Assert.Equal(HttpStatusCode.OK, gplayResp.StatusCode);
        var activated = await gplayResp.Content.ReadFromJsonAsync<BillingActivationResultDto>(Json);
        Assert.True(activated!.Activated);
        Assert.Equal(SubscriptionStatusCode.Active, activated.Subscription!.Status);
    }

    private static async Task<HttpResponseMessage> PostSignedWebhookAsync(
        CloudApiFactory factory,
        byte[] rawBody,
        string signatureHex)
    {
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
        {
            Content = new ByteArrayContent(rawBody),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-PayOS-Signature", signatureHex);
        return await client.SendAsync(request);
    }

    private static string ComputeHexHmac(string secret, byte[] body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    private static async Task<(string DesktopToken, string MobileToken, Guid FamilyId)> PairFamilyAsync(HttpClient anonymous)
    {
        var sessionResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        var session = await sessionResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android"));
        var claimed = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        return (session.DesktopToken, claimed!.MobileToken, claimed.FamilyId);
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
