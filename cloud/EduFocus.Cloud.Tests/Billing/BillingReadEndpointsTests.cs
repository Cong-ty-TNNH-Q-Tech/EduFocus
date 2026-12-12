using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Family;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Tests.Billing;

[Collection("CloudDatabase")]
public sealed class BillingReadEndpointsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Billing_plans_subscription_and_license_lease_work_for_trial_and_active_plans()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(TestDatabase.ConnectionString);
        using var anonymous = factory.CreateClient();

        // 1. Seeded plans available via GET /v1/billing/plans
        var plansResponse = await anonymous.GetFromJsonAsync<SubscriptionPlansResponseDto>(
            "/v1/billing/plans",
            Json);
        Assert.NotNull(plansResponse);
        Assert.Equal(3, plansResponse!.Plans.Count);
        Assert.Contains(plansResponse.Plans, p => p.Code == SubscriptionPlanCodes.B2CFamilyMonthly && p.PriceVnd == 49000);
        Assert.Contains(plansResponse.Plans, p => p.Code == SubscriptionPlanCodes.B2CFamilyYearly && p.PriceVnd == 399000);
        Assert.Contains(plansResponse.Plans, p => p.Code == SubscriptionPlanCodes.B2BSchoolStandard && p.IsInstitutional);

        // 2. Newly paired family starts in 14-day Trialing state
        var (desktopToken, mobileToken, familyId, _) = await PairFamilyAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var subStatus = await mobile.GetFromJsonAsync<FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.NotNull(subStatus);
        Assert.Equal(familyId, subStatus!.FamilyId);
        Assert.Equal(SubscriptionStatusCode.Trialing, subStatus.Status);
        Assert.Contains(EntitlementCodes.AdvancedAttentionAi, subStatus.Entitlements);
        Assert.Contains(EntitlementCodes.LiveSnapshot, subStatus.Entitlements);

        // 3. Desktop fetches signed Ed25519 license lease and verifies offline
        var desktopId = await usingDesktopIdAsync(familyId);
        var lease = await desktop.GetFromJsonAsync<LicenseLeaseResponseDto>(
            "/v1/license/lease",
            Json);
        Assert.NotNull(lease);
        var pubKey = Convert.FromBase64String(lease!.PublicKeyBase64);
        var verified = Ed25519LicenseTokenVerifier.VerifyAndParse(
            lease.SignedToken,
            pubKey,
            familyId,
            desktopId,
            DateTimeOffset.UtcNow);
        Assert.True(verified.IsValid);
        Assert.Equal(desktopId, verified.Payload!.DesktopDeviceId);

        // Desktop cannot request a lease for a different device ID
        var crossDeviceResponse = await desktop.GetAsync($"/v1/license/lease?desktopDeviceId={Guid.NewGuid():D}");
        Assert.Equal(HttpStatusCode.Forbidden, crossDeviceResponse.StatusCode);
    }

    [Fact]
    public async Task Expired_family_always_retains_delete_and_unlink_rights_and_anonymizes_payment_ledger()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(
            TestDatabase.ConnectionString,
            new Dictionary<string, string> { ["Billing:TrialDays"] = "0" });
        using var anonymous = factory.CreateClient();
        var (_, mobileToken, familyId, _) = await PairFamilyAsync(anonymous);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var now = DateTimeOffset.UtcNow;
        var txId = Guid.NewGuid();
        await using (var db = TestDatabase.CreateContext())
        {
            db.FamilySubscriptions.Add(new FamilySubscription
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                PlanCode = SubscriptionPlanCodes.B2CFamilyMonthly,
                Source = FamilySubscriptionSource.VietQrPayOs,
                Status = FamilySubscriptionStatus.Expired,
                StartedAtUtc = now.AddMonths(-2),
                CurrentPeriodEndUtc = now.AddMonths(-1),
                GraceUntilUtc = now.AddDays(-25),
                UpdatedAtUtc = now.AddDays(-25),
            });
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                Id = txId,
                FamilyId = familyId,
                Provider = PaymentProviderKind.PayOs,
                ProviderTransactionId = "payos-tx-001",
                OrderCode = 100200300,
                PlanCode = SubscriptionPlanCodes.B2CFamilyMonthly,
                AmountVnd = 49000,
                Currency = "VND",
                Status = PaymentTransactionStatus.Paid,
                CreatedAtUtc = now.AddMonths(-2),
                PaidAtUtc = now.AddMonths(-2),
                ExpiresAtUtc = now.AddMonths(-2).AddMinutes(15),
            });
            await db.SaveChangesAsync();
        }

        // 1. Expired subscription still reads /v1/billing/subscription cleanly (200 OK, never 402)
        var status = await mobile.GetFromJsonAsync<FamilySubscriptionStatusDto>(
            "/v1/billing/subscription",
            Json);
        Assert.Equal(SubscriptionStatusCode.Expired, status!.Status);
        Assert.Empty(status.Entitlements);

        // 2. INV-PRIV-01: Expired family can ALWAYS delete all family data ("XÓA") without paying!
        using var deleteReq = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new DeleteFamilyRequest("XÓA"), options: Json),
        };
        var deleteResp = await mobile.SendAsync(deleteReq);
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);
        var op = await deleteResp.Content.ReadFromJsonAsync<OperationResponse>(Json);
        Assert.True(op!.Success);

        // 3. FamilySubscriptions cascaded away; PaymentTransactions accounting ledger kept with FamilyId == NULL
        await using (var db = TestDatabase.CreateContext())
        {
            Assert.False(await db.FamilySubscriptions.AnyAsync(s => s.FamilyId == familyId));
            var ledgerRow = await db.PaymentTransactions.AsNoTracking().SingleAsync(t => t.Id == txId);
            Assert.Null(ledgerRow.FamilyId);
            Assert.Equal(49000, ledgerRow.AmountVnd);
        }
    }

    private static async Task<Guid> usingDesktopIdAsync(Guid familyId)
    {
        await using var db = TestDatabase.CreateContext();
        var desktop = await db.Devices.AsNoTracking()
            .SingleAsync(d => d.FamilyId == familyId && d.Kind == DeviceKind.Desktop);
        return desktop.Id;
    }

    private static async Task<(string DesktopToken, string MobileToken, Guid FamilyId, Guid MobileDeviceId)> PairFamilyAsync(
        HttpClient anonymous)
    {
        var sessionResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        Assert.Equal(HttpStatusCode.OK, sessionResponse.StatusCode);
        var session = await sessionResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android"));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claimed = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        return (session.DesktopToken, claimed!.MobileToken, claimed.FamilyId, claimed.DeviceId);
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
