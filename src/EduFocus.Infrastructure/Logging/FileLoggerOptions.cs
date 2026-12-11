namespace EduFocus.Infrastructure.Logging;

/// <summary>
/// File logger settings. Logs live under the current user's local application
/// data so writing never requires administrator rights; the default keeps 14
/// days of files capped at 10 MB each (system architecture §12). When running
/// under non-interactive SYSTEM profiles where LocalApplicationData is empty
/// or points inside <c>systemprofile</c>, falls back safely to the OS temp folder (#166).
/// </summary>
public sealed record FileLoggerOptions
{
    public const int DefaultRetentionDays = 14;
    public const long DefaultFileSizeLimitBytes = 10 * 1024 * 1024;

    public static string DefaultDirectory =>
        ResolveDefaultDirectory(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.GetTempPath());

    public static string ResolveDefaultDirectory(string? localApplicationDataPath, string? tempPath)
    {
        if (!string.IsNullOrWhiteSpace(localApplicationDataPath)
            && Path.IsPathRooted(localApplicationDataPath)
            && !localApplicationDataPath.Contains("systemprofile", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(localApplicationDataPath, "EduFocus", "logs");
        }

        var safeTemp = !string.IsNullOrWhiteSpace(tempPath) && Path.IsPathRooted(tempPath)
            ? tempPath
            : Path.GetTempPath();
        return Path.Combine(safeTemp, "EduFocus", "logs");
    }

    public string DirectoryPath { get; init; } = DefaultDirectory;

    public int RetentionDays { get; init; } = DefaultRetentionDays;

    public long FileSizeLimitBytes { get; init; } = DefaultFileSizeLimitBytes;
}
