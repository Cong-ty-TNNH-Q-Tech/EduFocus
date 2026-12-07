using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;

namespace EduFocus.Ports.DTOs;

/// <summary>One app or website with the foreground seconds attributed to it.</summary>
public sealed record SessionActivityItem(string Name, int Seconds);

/// <summary>
/// Name-level rollup of a single study session. Rows whose whole duration was
/// idle and rows without an app/domain are excluded; websites win over the
/// browser app name so a page is never counted twice.
/// </summary>
public sealed record SessionActivitySummary(
    IReadOnlyList<SessionActivityItem> Apps,
    IReadOnlyList<SessionActivityItem> Websites,
    bool AppsTruncated,
    bool WebsitesTruncated,
    int TotalSeconds);

/// <summary>Everything needed to build the end-of-session cloud report.</summary>
public sealed record SessionActivityReportSource(
    StudySession Session,
    SessionActivitySummary Activity);
