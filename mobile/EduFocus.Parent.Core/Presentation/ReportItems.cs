using System.Globalization;
using EduFocus.Cloud.Contracts.Reports;

namespace EduFocus.Parent.Core.Presentation;

public sealed class ReportDayItem
{
    public ReportDayItem(DailySummaryDto summary, DateOnly today)
    {
        Summary = summary;
        Date = summary.LocalDate;
        IsToday = summary.LocalDate == today;
        DateText = IsToday
            ? $"{VietnameseFormat.DateLong(summary.LocalDate)} (hôm nay)"
            : VietnameseFormat.DateLong(summary.LocalDate);
        StudyText = VietnameseFormat.Duration(summary.StudySeconds);
        AttentionText = VietnameseFormat.Percent(summary.AttentionPercent);
        CoverageText = VietnameseFormat.Percent(summary.CoveragePercent);
        BlockedText = summary.BlockedAttempts.ToString(CultureInfo.InvariantCulture);
        YawnText = $"{summary.YawnCount.ToString(CultureInfo.InvariantCulture)} lần";
        GazeDistractedText = VietnameseFormat.Duration(summary.GazeDistractedSeconds);
        DrowsyText = VietnameseFormat.Duration(summary.DrowsySeconds);
        HasFatigueMetrics = summary.YawnCount > 0 || summary.GazeDistractedSeconds > 0 || summary.DrowsySeconds > 0;
        FatigueSummaryText = BuildFatigueSummary(summary.YawnCount, summary.GazeDistractedSeconds, summary.DrowsySeconds);
        ShowCoverageWarning = summary.CoveragePercent is { } coverage && coverage < 50;
    }

    public DailySummaryDto Summary { get; }

    public DateOnly Date { get; }

    public bool IsToday { get; }

    public string DateText { get; }

    public string StudyText { get; }

    public string AttentionText { get; }

    public string CoverageText { get; }

    public string BlockedText { get; }

    public string YawnText { get; }

    public string GazeDistractedText { get; }

    public string DrowsyText { get; }

    public bool HasFatigueMetrics { get; }

    public string FatigueSummaryText { get; }

    public bool ShowCoverageWarning { get; }

    public string AttentionCoverageText => $"Tập trung {AttentionText} · Độ phủ {CoverageText}";

    internal static string BuildFatigueSummary(int yawnCount, long gazeDistractedSeconds, long drowsySeconds)
    {
        var parts = new List<string>(3);
        if (yawnCount > 0)
            parts.Add($"Ngáp {yawnCount.ToString(CultureInfo.InvariantCulture)} lần");
        if (gazeDistractedSeconds > 0)
            parts.Add($"Liếc mắt {VietnameseFormat.Duration(gazeDistractedSeconds)}");
        if (drowsySeconds > 0)
            parts.Add($"Mỏi mắt {VietnameseFormat.Duration(drowsySeconds)}");
        return string.Join(" · ", parts);
    }
}

public sealed record ChartBarItem(string Label, long Seconds, bool IsToday);
