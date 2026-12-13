using System.Globalization;

namespace EduFocus.Parent.Core.Presentation;

public static class FamilyCalendar
{
    public const string DefaultTimeZoneId = "Asia/Ho_Chi_Minh";

    public static TimeZoneInfo Resolve(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId)
        && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var zone)
            ? zone
            : TimeZoneInfo.Local;

    public static DateOnly Today(DateTimeOffset utcNow, string? timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, Resolve(timeZoneId)).Date);

    /// <summary>
    /// Detects synthetic Android/Java offset-only timezone IDs such as <c>GMT+07:00</c>,
    /// <c>UTC+7</c>, or <c>Custom</c> that are not present in Linux server <c>tzdata</c>.
    /// </summary>
    public static bool IsSyntheticOffsetTimeZoneId(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return true;

        var trimmed = timeZoneId.Trim();
        if (string.Equals(trimmed, "Custom", StringComparison.OrdinalIgnoreCase))
            return true;

        // "Etc/GMT-7" and "Etc/UTC" and "UTC" are valid IANA tzdata IDs; bare "GMT+07:00" / "UTC+07:00" are not.
        if (trimmed.StartsWith("GMT+", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("GMT-", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("UTC+", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("UTC-", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith('+')
            || trimmed.StartsWith('-'))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns a clean IANA timezone ID for <c>POST /v1/pairing/claim</c>, or <see langword="null"/>
    /// when the device uses a synthetic offset or unmapped OEM timezone ID.
    /// </summary>
    public static string? TryNormalizeIanaForClaim(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || IsSyntheticOffsetTimeZoneId(candidate))
            return null;

        var trimmed = candidate.Trim();
        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(trimmed, out var iana)
            && !string.IsNullOrWhiteSpace(iana))
        {
            return iana;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out _)
            ? trimmed
            : null;
    }

    /// <summary>
    /// Resolves a valid server-accepted IANA timezone ID for <c>PUT /v1/preferences</c>,
    /// mapping synthetic GMT/UTC offsets (such as <c>GMT+07:00</c>) to a safe IANA zone.
    /// </summary>
    public static string NormalizeIanaOrFallback(
        string? candidate,
        TimeSpan? fallbackUtcOffset = null,
        string? secondaryCandidate = null)
    {
        if (TryNormalizeIanaForClaim(candidate) is { } validPrimary)
            return validPrimary;

        if (TryNormalizeIanaForClaim(secondaryCandidate) is { } validSecondary)
            return validSecondary;

        if (TryParseSyntheticUtcOffset(candidate, out var parsedOffset))
            return MapUtcOffsetToIana(parsedOffset);

        if (TryParseSyntheticUtcOffset(secondaryCandidate, out var parsedSecondaryOffset))
            return MapUtcOffsetToIana(parsedSecondaryOffset);

        if (fallbackUtcOffset is { } offset)
            return MapUtcOffsetToIana(offset);

        return DefaultTimeZoneId;
    }

    private static bool TryParseSyntheticUtcOffset(string? candidate, out TimeSpan offset)
    {
        offset = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(candidate))
            return false;

        var trimmed = candidate.Trim();
        ReadOnlySpan<char> span = trimmed;
        if (span.StartsWith("GMT", StringComparison.OrdinalIgnoreCase)
            || span.StartsWith("UTC", StringComparison.OrdinalIgnoreCase))
        {
            span = span[3..].Trim();
        }

        if (span.IsEmpty)
            return false;

        var sign = 1;
        if (span[0] == '+')
        {
            span = span[1..];
        }
        else if (span[0] == '-')
        {
            sign = -1;
            span = span[1..];
        }
        else
        {
            return false;
        }

        var colonIdx = span.IndexOf(':');
        if (colonIdx >= 0)
        {
            if (int.TryParse(span[..colonIdx], NumberStyles.None, CultureInfo.InvariantCulture, out var h)
                && int.TryParse(span[(colonIdx + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
                && h <= 14
                && m < 60)
            {
                offset = TimeSpan.FromMinutes(sign * ((h * 60) + m));
                return true;
            }

            return false;
        }

        if (int.TryParse(span, NumberStyles.None, CultureInfo.InvariantCulture, out var hoursOnly)
            && hoursOnly <= 14)
        {
            offset = TimeSpan.FromHours(sign * hoursOnly);
            return true;
        }

        return false;
    }

    private static string MapUtcOffsetToIana(TimeSpan offset)
    {
        if (offset == TimeSpan.FromHours(7))
            return DefaultTimeZoneId;

        if (offset == TimeSpan.Zero)
            return "Etc/UTC";

        if (offset.Minutes == 0 && offset.Seconds == 0)
        {
            var hours = (int)offset.TotalHours;
            if (hours is >= -12 and <= 14)
            {
                // POSIX Etc/GMT sign convention is inverted: UTC+8 == Etc/GMT-8, UTC-5 == Etc/GMT+5.
                var posixSign = hours > 0 ? "-" : "+";
                return string.Create(CultureInfo.InvariantCulture, $"Etc/GMT{posixSign}{Math.Abs(hours)}");
            }
        }

        return DefaultTimeZoneId;
    }
}
