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

    [Theory]
    [InlineData("CANCELLED")]
    [InlineData("FAILED")]
    [InlineData("EXPIRED")]
    public async Task Webhook_with_cancelled_failed_or_expired_status_marks_order_failed_and_never_activates_subscription(string terminalStatus)
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:PayOsWebhookSecret"] = WebhookSecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, familyId) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var checkoutResp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyYearly),
            Json);
        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkout = (await checkoutResp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

        var body = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, $"payos-{terminalStatus.ToLowerInvariant()}-1", 399000, terminalStatus),
            Json);
        using var resp = await PostSignedWebhookAsync(factory, body, ComputeHexHmac(WebhookSecret, body));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var dto = (await resp.Content.ReadFromJsonAsync<BillingActivationResultDto>(Json))!;
        Assert.False(dto.Activated);

        var subStatus = (await mobile.GetFromJsonAsync<FamilySubscriptionStatusDto>("/v1/billing/subscription", Json))!;
        Assert.Equal(SubscriptionStatusCode.Expired, subStatus.Status);
        Assert.Empty(subStatus.Entitlements);

        await using (var db = TestDatabase.CreateContext())
        {
            var tx = await db.PaymentTransactions.SingleAsync(t => t.OrderCode == checkout.OrderCode);
            Assert.Equal(EduFocus.Cloud.Data.Entities.PaymentTransactionStatus.Failed, tx.Status);
            Assert.Null(tx.PaidAtUtc);
            Assert.True(await db.CloudAuditLogs.AnyAsync(a => a.FamilyId == familyId && a.Action == "BillingWebhookOrderNotPaid"));
        }

        // Subsequent PAID webhook on an already-failed/cancelled order must be rejected (409) without activating.
        var latePaidBody = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "payos-late-paid-after-cancel", 399000, "PAID"),
            Json);
        using var latePaidResp = await PostSignedWebhookAsync(factory, latePaidBody, ComputeHexHmac(WebhookSecret, latePaidBody));
        Assert.Equal(HttpStatusCode.Conflict, latePaidResp.StatusCode);
    }

    [Fact]
    public async Task Rejects_expired_sandbox_checkout_and_rejects_activation_on_soft_deleted_family()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:Provider"] = "Sandbox",
                ["Billing:PayOsWebhookSecret"] = WebhookSecret,
                ["Billing:GooglePlayVerificationSecret"] = GooglePlaySecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, familyId) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        // 1. Expired sandbox checkout MUST be rejected with 410 Gone
        var expiredCheckout = (await (await mobile.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

        await using (var db = TestDatabase.CreateContext())
        {
            await db.PaymentTransactions
                .Where(t => t.OrderCode == expiredCheckout.OrderCode)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        var expiredCompleteResp = await mobile.PostAsJsonAsync(
            "/v1/billing/sandbox/complete",
            new SandboxCompleteCheckoutRequest(expiredCheckout.OrderCode),
            Json);
        Assert.Equal(HttpStatusCode.Gone, expiredCompleteResp.StatusCode);

        // 2. Valid sandbox checkout records ManualGrant source
        var validCheckout = (await (await mobile.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;
        var validCompleteResp = await mobile.PostAsJsonAsync(
            "/v1/billing/sandbox/complete",
            new SandboxCompleteCheckoutRequest(validCheckout.OrderCode),
            Json);
        Assert.Equal(HttpStatusCode.OK, validCompleteResp.StatusCode);
        var validDto = (await validCompleteResp.Content.ReadFromJsonAsync<BillingActivationResultDto>(Json))!;
        Assert.True(validDto.Activated);
        Assert.Equal(SubscriptionSourceCode.ManualGrant, validDto.Subscription!.Source);

        // 3. Soft-deleted family (DeletedAtUtc != null) MUST reject webhook and Google Play activations with 404 NotFound
        var softDelCheckout = (await (await mobile.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

        await using (var db = TestDatabase.CreateContext())
        {
            await db.Families
                .Where(f => f.Id == familyId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAtUtc, DateTimeOffset.UtcNow));
        }

        var webhookBody = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(softDelCheckout.OrderCode, "sandbox-soft-deleted-1", 49000, "PAID"),
            Json);
        using var softDelWebhookReq = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/sandbox")
        {
            Content = new ByteArrayContent(webhookBody),
        };
        softDelWebhookReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        softDelWebhookReq.Headers.Add("X-Webhook-Signature", ComputeHexHmac(WebhookSecret, webhookBody));
        using var softDelWebhookResp = await anonymous.SendAsync(softDelWebhookReq);
        Assert.Equal(HttpStatusCode.NotFound, softDelWebhookResp.StatusCode);

        var obf = GooglePlayBillingVerifier.ComputeObfuscatedAccountId(familyId);
        var canonical = Encoding.UTF8.GetBytes($"{SubscriptionPlanCodes.B2CFamilyMonthly}|GPA.SOFTDEL|tok-sd|{obf}");
        var gplaySig = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(GooglePlaySecret), canonical));
        var softDelGplayResp = await mobile.PostAsJsonAsync(
            "/v1/billing/google-play/verify",
            new GooglePlayVerifyRequest(SubscriptionPlanCodes.B2CFamilyMonthly, "tok-sd", "GPA.SOFTDEL", obf, gplaySig),
            Json);
        Assert.True(softDelGplayResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        await using (var db = TestDatabase.CreateContext())
        {
            var softDelTx = await db.PaymentTransactions.SingleAsync(t => t.OrderCode == softDelCheckout.OrderCode);
            Assert.Equal(EduFocus.Cloud.Data.Entities.PaymentTransactionStatus.Pending, softDelTx.Status);
            Assert.False(await db.PaymentTransactions.AnyAsync(t => t.ProviderTransactionId == "GPA.SOFTDEL"));
        }
    }

    [Fact]
    public async Task Webhook_with_pending_status_leaves_order_pending_and_rejects_sandbox_webhook_when_gateway_is_not_sandbox()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string>
            {
                ["Billing:Provider"] = "VietQrPayOs",
                ["Billing:PayOsWebhookSecret"] = WebhookSecret,
                ["Billing:TrialDays"] = "0",
            });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, _) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var checkout = (await (await mobile.PostAsJsonAsync(
                "/v1/billing/checkout",
                new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
                Json))
            .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

        var pendingBody = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "payos-pending-1", 49000, "PENDING"),
            Json);
        using var pendingResp = await PostSignedWebhookAsync(factory, pendingBody, ComputeHexHmac(WebhookSecret, pendingBody));
        Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
        var pendingDto = (await pendingResp.Content.ReadFromJsonAsync<BillingActivationResultDto>(Json))!;
        Assert.False(pendingDto.Activated);

        await using (var db = TestDatabase.CreateContext())
        {
            var tx = await db.PaymentTransactions.SingleAsync(t => t.OrderCode == checkout.OrderCode);
            Assert.Equal(EduFocus.Cloud.Data.Entities.PaymentTransactionStatus.Pending, tx.Status);
        }

        // Sandbox webhook route must return 403 when active gateway is VietQrPayOs
        using var client = factory.CreateClient();
        var paidBody = JsonSerializer.SerializeToUtf8Bytes(
            new PayOsWebhookPayload(checkout.OrderCode, "sandbox-spoof-1", 49000, "PAID"),
            Json);
        using var sandboxReq = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/sandbox")
        {
            Content = new ByteArrayContent(paidBody),
        };
        sandboxReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        sandboxReq.Headers.Add("X-Webhook-Signature", ComputeHexHmac(WebhookSecret, paidBody));
        using var sandboxResp = await client.SendAsync(sandboxReq);
        Assert.Equal(HttpStatusCode.Forbidden, sandboxResp.StatusCode);
    }

    [Fact]
    public async Task Production_environment_fails_closed_when_billing_hmac_secrets_unset_and_blocks_public_dev_secrets()
    {
        await TestDatabase.ResetAsync();

        // 1. Default Production (no Billing secrets set) starts cleanly for free features,
        //    but MUST fail closed (401) against forged webhooks signed with the public dev secret!
        await using (var prodDefault = new ProductionBillingFactory(TestDatabase.ConnectionString, new Dictionary<string, string?>()))
        {
            using var anon = prodDefault.CreateClient();
            var (_, mobileToken, familyId) = await PairFamilyAsync(anon);
            using var mobile = new HttpClient(prodDefault.Server.CreateHandler()) { BaseAddress = prodDefault.Server.BaseAddress };
            mobile.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mobileToken);

            var checkout = (await (await mobile.PostAsJsonAsync(
                    "/v1/billing/checkout",
                    new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyYearly),
                    Json))
                .Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;

            var forgedWebhook = JsonSerializer.SerializeToUtf8Bytes(
                new PayOsWebhookPayload(checkout.OrderCode, "forged-dev-hmac-1", 399000, "PAID"),
                Json);
            var forgedSig = ComputeHexHmac("dev-payos-webhook-hmac-secret-key-2026", forgedWebhook);
            using var webhookReq = new HttpRequestMessage(HttpMethod.Post, "/v1/billing/webhooks/payos")
            {
                Content = new ByteArrayContent(forgedWebhook),
            };
            webhookReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            webhookReq.Headers.Add("X-PayOS-Signature", forgedSig);
            using var forgedResp = await anon.SendAsync(webhookReq);
            Assert.Equal(HttpStatusCode.Unauthorized, forgedResp.StatusCode);

            var obf = GooglePlayBillingVerifier.ComputeObfuscatedAccountId(familyId);
            var canonical = Encoding.UTF8.GetBytes($"{SubscriptionPlanCodes.B2CFamilyYearly}|GPA.9999|tok-999|{obf}");
            var forgedGplaySig = Convert.ToBase64String(
                HMACSHA256.HashData(Encoding.UTF8.GetBytes("dev-google-play-verify-hmac-secret-2026"), canonical));
            var gplayResp = await mobile.PostAsJsonAsync(
                "/v1/billing/google-play/verify",
                new GooglePlayVerifyRequest(SubscriptionPlanCodes.B2CFamilyYearly, "tok-999", "GPA.9999", obf, forgedGplaySig),
                Json);
            Assert.Equal(HttpStatusCode.Unauthorized, gplayResp.StatusCode);
        }

        // 2. Explicitly configuring the public dev PayOS secret in Production MUST fail OptionsValidationException on startup!
        await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(async () =>
        {
            await using var badProd = new ProductionBillingFactory(
                TestDatabase.ConnectionString,
                new Dictionary<string, string?>
                {
                    ["Billing:PayOsWebhookSecret"] = "dev-payos-webhook-hmac-secret-key-2026",
                });
            using var _ = badProd.CreateClient();
            await Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Checkout_order_code_collision_retry_detaches_failed_audit_log_so_no_phantom_audit_is_saved()
    {
        await TestDatabase.ResetAsync();
        var sequence = new Queue<long>([777_000_111L, 777_000_111L, 777_000_222L]);
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            configureServices: services =>
            {
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.RemoveAll<IOrderCodeGenerator>(services);
                Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<IOrderCodeGenerator>(
                    services,
                    new QueuedOrderCodeGenerator(sequence));
            });

        using var anonymous = factory.CreateClient();
        var (_, mobileToken, _) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var firstResp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
            Json);
        Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);
        var first = (await firstResp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;
        Assert.Equal(777_000_111L, first.OrderCode);

        // Second checkout hits DbUpdateException on 777_000_111L and retries cleanly onto 777_000_222L.
        var secondResp = await mobile.PostAsJsonAsync(
            "/v1/billing/checkout",
            new CreateCheckoutRequest(SubscriptionPlanCodes.B2CFamilyMonthly),
            Json);
        Assert.Equal(HttpStatusCode.OK, secondResp.StatusCode);
        var second = (await secondResp.Content.ReadFromJsonAsync<CheckoutSessionDto>(Json))!;
        Assert.Equal(777_000_222L, second.OrderCode);

        await using var db = TestDatabase.CreateContext();
        var checkoutAudits = await db.CloudAuditLogs
            .Where(a => a.Action == "BillingCheckoutCreated")
            .ToListAsync();
        Assert.Equal(2, checkoutAudits.Count);
        Assert.Equal(1, checkoutAudits.Count(a => a.MetadataJson.Contains("777000111", StringComparison.Ordinal)));
        Assert.Equal(1, checkoutAudits.Count(a => a.MetadataJson.Contains("777000222", StringComparison.Ordinal)));
    }

    private sealed class QueuedOrderCodeGenerator(Queue<long> codes) : IOrderCodeGenerator
    {
        public long Next(DateTimeOffset nowUtc)
        {
            lock (codes)
            {
                return codes.Dequeue();
            }
        }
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

    private sealed class ProductionBillingFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?> settings)
        : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
    {
        protected override Microsoft.Extensions.Hosting.IHost CreateHost(Microsoft.Extensions.Hosting.IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config =>
            {
                Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(config, BuildOverrides());
            });

            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            Microsoft.AspNetCore.Hosting.HostingAbstractionsWebHostBuilderExtensions.UseEnvironment(builder, "Production");
            foreach (var (key, value) in BuildOverrides())
            {
                builder.UseSetting(key, value);
            }
        }

        private Dictionary<string, string?> BuildOverrides()
        {
            var overrides = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Sqlite"] = connectionString,
                ["EDUFOCUS_CLOUD_PUBLIC_URL"] = "",
                ["EDUFOCUS_CLOUD_AUTO_MIGRATE"] = "false",
                ["Jobs:Enabled"] = "false",
                ["Push:Enabled"] = "false",
                ["Push:WebSocketEnabled"] = "false",
                ["Billing:TrialDays"] = "0",
            };

            foreach (var (key, value) in settings)
            {
                overrides[key] = value;
            }

            return overrides;
        }
    }
}
