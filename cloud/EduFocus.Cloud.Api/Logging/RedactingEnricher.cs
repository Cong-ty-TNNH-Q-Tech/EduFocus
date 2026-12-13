using Serilog.Core;
using Serilog.Events;

namespace EduFocus.Cloud.Api.Logging;

public sealed class RedactingEnricher : ILogEventEnricher
{
    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "adminApiKey",
        "auth",
        "authorization",
        "ciphertext",
        "code",
        "desktopToken",
        "endpoint",
        "googlePlayVerificationSecret",
        "licenseSigningPrivateKey",
        "licenseSigningPrivateKeyBase64",
        "mobileToken",
        "p256dh",
        "pairingCode",
        "password",
        "payOsWebhookSecret",
        "platformAdminApiKey",
        "privateKey",
        "purchaseToken",
        "schoolAdminApiKey",
        "secret",
        "signature",
        "signedToken",
        "token",
        "vapidPrivateKey",
        "voucherCode",
        "webhookSecret",
        "x-platform-admin-key",
        "x-school-admin-key",
    };

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var property in logEvent.Properties.ToList())
        {
            if (SensitiveNames.Contains(property.Key))
            {
                logEvent.AddOrUpdateProperty(
                    propertyFactory.CreateProperty(property.Key, "[REDACTED]"));
            }
        }
    }
}
