namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Normalizes the desktop zone id for the cloud relay. The server resolves
/// IANA ids, while Windows reports ids such as "SE Asia Standard Time", so the
/// payload only carries a convertible id and falls back to null (the family
/// zone) otherwise.
/// </summary>
internal static class CloudTimeZones
{
    private const int MaxIdLength = 64;

    private static readonly Dictionary<string, string> WindowsFallbackIanaMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SE Asia Standard Time"] = "Asia/Bangkok",
            ["UTC"] = "Etc/UTC",
            ["Singapore Standard Time"] = "Asia/Singapore",
            ["China Standard Time"] = "Asia/Shanghai",
            ["Tokyo Standard Time"] = "Asia/Tokyo",
            ["Korea Standard Time"] = "Asia/Seoul",
            ["India Standard Time"] = "Asia/Kolkata",
            ["AUS Eastern Standard Time"] = "Australia/Sydney",
            ["GMT Standard Time"] = "Europe/London",
            ["W. Europe Standard Time"] = "Europe/Berlin",
            ["Romance Standard Time"] = "Europe/Paris",
            ["Eastern Standard Time"] = "America/New_York",
            ["Central Standard Time"] = "America/Chicago",
            ["Mountain Standard Time"] = "America/Denver",
            ["Pacific Standard Time"] = "America/Los_Angeles",
        };

    public static string? ToSendableId(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var id = zone.Id?.Trim();
        if (string.IsNullOrEmpty(id))
            return null;

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana)
            && !string.IsNullOrEmpty(iana)
            && iana.Length <= MaxIdLength)
        {
            return iana;
        }

        if (id.Length <= MaxIdLength
            && id.Contains('/')
            && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
        {
            return id;
        }

        if (WindowsFallbackIanaMap.TryGetValue(id, out var mappedIana)
            && mappedIana.Length <= MaxIdLength)
        {
            return mappedIana;
        }

        return null;
    }
}
