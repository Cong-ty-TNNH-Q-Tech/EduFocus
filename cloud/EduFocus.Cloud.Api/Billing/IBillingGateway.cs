using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Data.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public sealed record BillingDraftCheckout(
    PaymentProviderKind Provider,
    string QrPayload,
    string CheckoutUrl,
    string BankBin,
    string AccountNumber,
    string AccountName,
    string TransferContent,
    bool IsSandbox);

public interface IOrderCodeGenerator
{
    long Next(DateTimeOffset nowUtc);
}

public sealed class DefaultOrderCodeGenerator : IOrderCodeGenerator
{
    public long Next(DateTimeOffset nowUtc)
    {
        var secondsPart = nowUtc.ToUnixTimeSeconds() % 10_000_000L;
        var randomPart = RandomNumberGenerator.GetInt32(100_000, 999_999);
        return (secondsPart * 1_000_000L) + randomPart;
    }
}

public interface IBillingGateway
{
    PaymentProviderKind ProviderKind { get; }

    bool IsSandbox { get; }

    BillingDraftCheckout BuildCheckout(
        long orderCode,
        SubscriptionPlan plan,
        DateTimeOffset expiresAtUtc);

    bool VerifyWebhookSignature(ReadOnlySpan<byte> rawBody, string? providedSignature);
}

public static class VietQrEmvCoBuilder
{
    public static string BuildDynamicVietQr(
        string bankBin,
        string accountNumber,
        long amountVnd,
        string transferContent)
    {
        var cleanBin = string.IsNullOrWhiteSpace(bankBin) ? "970422" : bankBin.Trim();
        var cleanAcct = string.IsNullOrWhiteSpace(accountNumber) ? "0888999777" : accountNumber.Trim();
        var beneficiary = Tlv("00", cleanBin) + Tlv("01", cleanAcct);
        var napasMerchant =
            Tlv("00", "A000000727") +
            Tlv("01", beneficiary) +
            Tlv("02", "QRIBFTTA");

        var additionalData = Tlv("08", SanitizeAscii(transferContent, 50));
        var payloadWithoutCrc =
            Tlv("00", "01") +
            Tlv("01", "12") +
            Tlv("38", napasMerchant) +
            Tlv("53", "704") +
            Tlv("54", amountVnd.ToString(CultureInfo.InvariantCulture)) +
            Tlv("58", "VN") +
            Tlv("62", additionalData) +
            "6304";

        var crc = ComputeCrc16Ccitt(Encoding.ASCII.GetBytes(payloadWithoutCrc));
        return payloadWithoutCrc + crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    public static ushort ComputeCrc16Ccitt(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    private static string Tlv(string id, string value) =>
        $"{id}{value.Length.ToString("D2", CultureInfo.InvariantCulture)}{value}";

    private static string SanitizeAscii(string value, int maxLength)
    {
        var sb = new StringBuilder(Math.Min(value.Length, maxLength));
        foreach (var ch in value)
        {
            if (ch is >= ' ' and <= '~')
            {
                sb.Append(ch);
                if (sb.Length == maxLength)
                {
                    break;
                }
            }
        }

        return sb.ToString();
    }
}

public sealed class VietQrPayOsBillingGateway(
    IOptions<BillingOptions> options,
    IHostEnvironment? environment = null) : IBillingGateway
{
    private readonly BillingOptions _options = options.Value;
    private readonly bool _isProduction = environment?.IsProduction() == true;

    public PaymentProviderKind ProviderKind => PaymentProviderKind.PayOs;

    public bool IsSandbox => false;

    public BillingDraftCheckout BuildCheckout(
        long orderCode,
        SubscriptionPlan plan,
        DateTimeOffset expiresAtUtc)
    {
        var transferContent = $"EDUFOCUS {orderCode}";
        var qrPayload = VietQrEmvCoBuilder.BuildDynamicVietQr(
            _options.VietQrBankBin,
            _options.VietQrAccountNumber,
            plan.PriceVnd,
            transferContent);
        var checkoutUrl = $"{_options.CheckoutBaseUrl.TrimEnd('/')}/{orderCode}";

        return new BillingDraftCheckout(
            PaymentProviderKind.PayOs,
            qrPayload,
            checkoutUrl,
            _options.VietQrBankBin,
            _options.VietQrAccountNumber,
            _options.VietQrAccountName,
            transferContent,
            IsSandbox: false);
    }

    public bool VerifyWebhookSignature(ReadOnlySpan<byte> rawBody, string? providedSignature)
    {
        if (_isProduction && (string.IsNullOrWhiteSpace(_options.PayOsWebhookSecret)
                || BillingOptions.UsesDefaultDevelopmentPayOsSecret(_options.PayOsWebhookSecret)))
        {
            return false;
        }

        return HmacSignatureVerifier.VerifyHmacSha256(_options.PayOsWebhookSecret, rawBody, providedSignature);
    }
}

public sealed class SandboxBillingGateway(
    IOptions<BillingOptions> options,
    IHostEnvironment? environment = null) : IBillingGateway
{
    private readonly BillingOptions _options = options.Value;
    private readonly bool _isProduction = environment?.IsProduction() == true;

    public PaymentProviderKind ProviderKind => PaymentProviderKind.Sandbox;

    public bool IsSandbox => true;

    public BillingDraftCheckout BuildCheckout(
        long orderCode,
        SubscriptionPlan plan,
        DateTimeOffset expiresAtUtc)
    {
        var transferContent = $"SANDBOX EDUFOCUS {orderCode}";
        var qrPayload = VietQrEmvCoBuilder.BuildDynamicVietQr(
            _options.VietQrBankBin,
            _options.VietQrAccountNumber,
            plan.PriceVnd,
            transferContent);
        var checkoutUrl = $"{_options.CheckoutBaseUrl.TrimEnd('/')}/sandbox/{orderCode}";

        return new BillingDraftCheckout(
            PaymentProviderKind.Sandbox,
            qrPayload,
            checkoutUrl,
            _options.VietQrBankBin,
            _options.VietQrAccountNumber,
            _options.VietQrAccountName,
            transferContent,
            IsSandbox: true);
    }

    public bool VerifyWebhookSignature(ReadOnlySpan<byte> rawBody, string? providedSignature)
    {
        if (_isProduction && (string.IsNullOrWhiteSpace(_options.PayOsWebhookSecret)
                || BillingOptions.UsesDefaultDevelopmentPayOsSecret(_options.PayOsWebhookSecret)))
        {
            return false;
        }

        return HmacSignatureVerifier.VerifyHmacSha256(_options.PayOsWebhookSecret, rawBody, providedSignature);
    }
}

public sealed class GooglePlayBillingVerifier(
    IOptions<BillingOptions> options,
    IHostEnvironment? environment = null)
{
    private readonly BillingOptions _options = options.Value;
    private readonly bool _isProduction = environment?.IsProduction() == true;

    public static string ComputeObfuscatedAccountId(Guid familyId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"edufocus-gplay:{familyId:D}")));

    public bool VerifyPurchase(
        Guid familyId,
        GooglePlayVerifyRequest request,
        out string? errorCode)
    {
        errorCode = null;
        if (string.IsNullOrWhiteSpace(request.PlanCode)
            || string.IsNullOrWhiteSpace(request.PurchaseToken)
            || string.IsNullOrWhiteSpace(request.OrderId)
            || string.IsNullOrWhiteSpace(request.ObfuscatedAccountId)
            || string.IsNullOrWhiteSpace(request.SignatureBase64))
        {
            errorCode = "invalid_purchase_payload";
            return false;
        }

        var expectedAccount = ComputeObfuscatedAccountId(familyId);
        var providedBytes = Encoding.UTF8.GetBytes(request.ObfuscatedAccountId.Trim().ToLowerInvariant());
        var expectedBytes = Encoding.UTF8.GetBytes(expectedAccount);
        if (!CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
        {
            errorCode = "account_binding_mismatch";
            return false;
        }

        var canonical = Encoding.UTF8.GetBytes(
            $"{request.PlanCode.Trim()}|{request.OrderId.Trim()}|{request.PurchaseToken.Trim()}|{expectedAccount}");
        if (_isProduction && (string.IsNullOrWhiteSpace(_options.GooglePlayVerificationSecret)
                || BillingOptions.UsesDefaultDevelopmentGooglePlaySecret(_options.GooglePlayVerificationSecret)))
        {
            errorCode = "invalid_purchase_signature";
            return false;
        }

        if (!HmacSignatureVerifier.VerifyHmacSha256(_options.GooglePlayVerificationSecret, canonical, request.SignatureBase64))
        {
            errorCode = "invalid_purchase_signature";
            return false;
        }

        return true;
    }
}

internal static class HmacSignatureVerifier
{
    public static bool VerifyHmacSha256(string secret, ReadOnlySpan<byte> payload, string? providedSignature)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(providedSignature))
        {
            return false;
        }

        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var expectedMac = HMACSHA256.HashData(keyBytes, payload);

        var cleaned = providedSignature.Trim();
        if (cleaned.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["sha256=".Length..].Trim();
        }

        byte[] candidateBytes;
        if (cleaned.Length == 64 && TryFromHex(cleaned, out var hexBytes))
        {
            candidateBytes = hexBytes;
        }
        else
        {
            try
            {
                candidateBytes = Convert.FromBase64String(cleaned);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return CryptographicOperations.FixedTimeEquals(expectedMac, candidateBytes);
    }

    private static bool TryFromHex(string hex, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromHexString(hex);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }
}
