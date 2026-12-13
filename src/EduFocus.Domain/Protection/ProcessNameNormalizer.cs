namespace EduFocus.Domain.Protection;

/// <summary>
/// Canonical process-name normalizer shared across domain rules, blocked-attempt
/// auditing, <c>ProcessWatcher</c>, and <c>WindowsProcessController</c> identity
/// verification (#228). Strips directory prefixes, surrounding whitespace, and
/// any number of stacked trailing <c>.exe</c> suffixes so renamed binaries such
/// as <c>Discord.exe.exe</c>, <c>game.exe.exe.exe</c>, or <c>discord .exe</c>
/// normalize identically everywhere.
/// </summary>
public static class ProcessNameNormalizer
{
    public const int MaxProcessNameLength = 128;

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var span = value.AsSpan().Trim();
        var separator = span.LastIndexOfAny('\\', '/');
        if (separator >= 0)
            span = span[(separator + 1)..].Trim();

        while (span.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            span = span[..^4].Trim();
        }

        if (span.Length is < 1 or > MaxProcessNameLength)
            return false;

        normalized = span.ToString().ToLowerInvariant();
        return true;
    }

    public static string? NormalizeOrNull(string? value) =>
        TryNormalize(value, out var normalized) ? normalized : null;
}
