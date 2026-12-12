using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public static class SchoolAdminAuthenticationDefaults
{
    public const string Scheme = "SchoolAdminKey";
    public const string HeaderName = "X-School-Admin-Key";
    public const string PlatformHeaderName = "X-Platform-Admin-Key";
    public const string KeyPrefix = "efsa_";
    public const string SchoolIdClaim = "school_org_id";
}

public static class SchoolAdminKeyGenerator
{
    public static (string RawKey, string HashHex) Create()
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        var raw = SchoolAdminAuthenticationDefaults.KeyPrefix + Base64Url.EncodeToString(secret);
        var hash = Hash(raw);
        return (raw, hash);
    }

    public static bool IsWellFormed(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return false;
        }

        var trimmed = rawKey.Trim();
        if (!trimmed.StartsWith(SchoolAdminAuthenticationDefaults.KeyPrefix, StringComparison.Ordinal)
            || trimmed.Length is < 24 or > 128)
        {
            return false;
        }

        var secretSpan = trimmed.AsSpan(SchoolAdminAuthenticationDefaults.KeyPrefix.Length);
        foreach (var ch in secretSpan)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    public static bool TryHash(string? rawKey, out string hashHex)
    {
        hashHex = string.Empty;
        if (!IsWellFormed(rawKey))
        {
            return false;
        }

        hashHex = Hash(rawKey!.Trim());
        return true;
    }

    private static string Hash(string rawKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"edufocus-school-admin:{rawKey}")));
}

/// <summary>
/// Isolated authentication handler for institutional school administrators (<c>INV-B2B-01</c>).
/// Authenticates ONLY via <c>X-School-Admin-Key</c> and grants ONLY <c>school_org_id</c>;
/// never grants <c>family_id</c>, <c>device_id</c>, or any family scope, so school keys
/// cannot access family reports, notifications, commands, or E2EE snapshots.
/// </summary>
public sealed class SchoolAdminAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    CloudDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(SchoolAdminAuthenticationDefaults.HeaderName, out var headerValues))
        {
            return AuthenticateResult.NoResult();
        }

        var rawKey = headerValues.ToString().Trim();
        if (!SchoolAdminKeyGenerator.TryHash(rawKey, out var hashHex))
        {
            Context.Items[PreAuthGuardMiddleware.AuthFailedItemKey] = true;
            return AuthenticateResult.Fail("invalid_school_admin_key");
        }

        var school = await db.SchoolOrganizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.AdminApiKeyHash == hashHex, Context.RequestAborted);
        if (school is null)
        {
            Context.Items[PreAuthGuardMiddleware.AuthFailedItemKey] = true;
            return AuthenticateResult.Fail("invalid_school_admin_key");
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(hashHex),
                Encoding.ASCII.GetBytes(school.AdminApiKeyHash)))
        {
            Context.Items[PreAuthGuardMiddleware.AuthFailedItemKey] = true;
            return AuthenticateResult.Fail("invalid_school_admin_key");
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, school.Id.ToString()),
            new Claim(SchoolAdminAuthenticationDefaults.SchoolIdClaim, school.Id.ToString()),
            new Claim("school_code", school.SchoolCode),
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
