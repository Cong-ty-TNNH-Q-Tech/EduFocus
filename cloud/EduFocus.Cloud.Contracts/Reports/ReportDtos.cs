using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Cloud.Contracts.Reports;

public sealed record DailySummaryDto(
    DateOnly LocalDate,
    string TimeZoneId,
    DateTimeOffset GeneratedAtUtc,
    int SessionsCount,
    long ActiveSeconds,
    long StudySeconds,
    long IdleSeconds,
    long OnlineClassSeconds,
    long MonitoringEligibleSeconds,
    long MonitoredSeconds,
    long FocusedSeconds,
    long DistractedSeconds,
    long AbsentSeconds,
    long DrowsySeconds,
    int BlockedAttempts,
    double? AttentionPercent,
    double? CoveragePercent,
    int YawnCount = 0,
    long GazeDistractedSeconds = 0);

public sealed record SessionReportItemDto(string Name, int Seconds);

public sealed record SessionReportSummaryDto(
    Guid Id,
    Guid SessionId,
    DateOnly LocalDate,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    SessionReportStatus Status,
    SessionReportTrigger Trigger,
    int TrackedSeconds,
    int AppCount,
    int WebsiteCount,
    bool AppsTruncated,
    bool WebsitesTruncated,
    IReadOnlyList<string> AppNames,
    IReadOnlyList<string> WebsiteNames,
    int YawnCount = 0,
    int DrowsySeconds = 0,
    int GazeDistractedSeconds = 0);

public sealed record SessionReportDetailDto(
    Guid Id,
    Guid SessionId,
    DateOnly LocalDate,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    SessionReportStatus Status,
    SessionReportTrigger Trigger,
    int TrackedSeconds,
    bool AppsTruncated,
    bool WebsitesTruncated,
    IReadOnlyList<SessionReportItemDto> Apps,
    IReadOnlyList<SessionReportItemDto> Websites,
    int YawnCount = 0,
    int DrowsySeconds = 0,
    int GazeDistractedSeconds = 0);
