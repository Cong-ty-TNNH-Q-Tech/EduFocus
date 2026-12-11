using System.Reflection;
using System.Text.RegularExpressions;

namespace EduFocus.WPF.Services;

public static class AppVersionInfo
{
    private static readonly Regex NoticeVersionPattern = new(
        @"Phiên bản\s+(?<ver>[0-9]+(?:\.[0-9]+)*)",
        RegexOptions.Compiled);

    public static string GetDisplayVersion(Assembly? assembly = null)
    {
        var target = assembly ?? typeof(AppVersionInfo).Assembly;
        var info = target
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
        {
            var plusIndex = info.IndexOf('+');
            var cleaned = (plusIndex >= 0 ? info[..plusIndex] : info).Trim();
            if (cleaned.Length > 0)
                return cleaned;
        }

        return target.GetName().Version?.ToString(3) ?? "1.0.0";
    }

    public static string BuildPrivacyNoticeSubtitle(Assembly? assembly = null)
    {
        var appVersion = GetDisplayVersion(assembly);
        string? noticeVersion = null;

        try
        {
            var markdown = PrivacyNoticeRenderer.ReadEmbeddedNotice();
            var match = NoticeVersionPattern.Match(markdown);
            if (match.Success)
                noticeVersion = match.Groups["ver"].Value;
        }
        catch
        {
        }

        return string.IsNullOrWhiteSpace(noticeVersion)
            ? $"EduFocus {appVersion} · Bản đang áp dụng được cài kèm tại docs\\privacy-notice.md"
            : $"EduFocus {appVersion} · Thông báo phiên bản {noticeVersion} (docs\\privacy-notice.md)";
    }

    public static string BuildOnboardingFooter(Assembly? assembly = null) =>
        $"EduFocus {GetDisplayVersion(assembly)} · Windows 10/11";
}
