using System.Security.Cryptography;
using System.Text;

namespace EduFocus.Cloud.Api.Billing;

/// <summary>
/// Generates and validates unambiguous institutional activation vouchers in the
/// format <c>EDU-SCH-XXXX-XXXX</c> using a 30-character Crockford-inspired alphabet
/// excluding <c>0</c>, <c>O</c>, <c>1</c>, <c>I</c>, and <c>L</c>, with a weighted
/// mod-30 check character at position 8.
/// </summary>
public static class SchoolVoucherCodeGenerator
{
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const string Prefix = "EDU-SCH-";

    public static string Generate()
    {
        Span<char> body = stackalloc char[8];
        for (var i = 0; i < 7; i++)
        {
            body[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        body[7] = ComputeChecksumChar(body[..7]);
        return $"{Prefix}{body[..4]}-{body[4..8]}";
    }

    public static bool TryNormalizeAndValidate(string? rawInput, out string normalizedCode)
    {
        normalizedCode = string.Empty;
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return false;
        }

        var compact = new StringBuilder(16);
        foreach (var ch in rawInput.Trim().ToUpperInvariant())
        {
            if (ch is '-' or ' ' or '\t')
            {
                continue;
            }

            compact.Append(ch);
            if (compact.Length > 20)
            {
                return false;
            }
        }

        var text = compact.ToString();
        ReadOnlySpan<char> body;
        if (text.StartsWith("EDUSCH", StringComparison.Ordinal))
        {
            body = text.AsSpan(6);
        }
        else
        {
            body = text.AsSpan();
        }

        if (body.Length != 8)
        {
            return false;
        }

        for (var i = 0; i < 8; i++)
        {
            if (!Alphabet.Contains(body[i]))
            {
                return false;
            }
        }

        var expectedCheck = ComputeChecksumChar(body[..7]);
        if (body[7] != expectedCheck)
        {
            return false;
        }

        normalizedCode = $"{Prefix}{body[..4]}-{body[4..8]}";
        return true;
    }

    public static string HashCode(string normalizedCode) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"edufocus-school-voucher:{normalizedCode}")));

    private static char ComputeChecksumChar(ReadOnlySpan<char> sevenChars)
    {
        var sum = 13;
        for (var i = 0; i < sevenChars.Length; i++)
        {
            var idx = Alphabet.IndexOf(sevenChars[i]);
            sum += (i + 2) * idx;
        }

        return Alphabet[sum % Alphabet.Length];
    }
}
