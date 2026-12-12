using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using EntityActivityKind = EduFocus.Cloud.Data.Entities.SessionActivityKind;
using EntityReportStatus = EduFocus.Cloud.Data.Entities.SessionReportStatus;
using EntityReportTrigger = EduFocus.Cloud.Data.Entities.SessionReportTrigger;
using ContractReportStatus = EduFocus.Cloud.Contracts.Sync.SessionReportStatus;
using ContractReportTrigger = EduFocus.Cloud.Contracts.Sync.SessionReportTrigger;

namespace EduFocus.Cloud.Api.Reports;

public static class ReportEndpoints
{
    public const int MaxRangeDays = 31;
    public const int DefaultSessionPageSize = 100;
    public const int MaxSessionPageSize = 200;

    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/reports/daily", GetDailyAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/reports/sessions", ListSessionsAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/reports/sessions/{sessionId:guid}", GetSessionAsync)
            .RequireAuthorization(AuthorizationPolicies.Read)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapDelete("/reports/sessions/{sessionId:guid}", DeleteSessionAsync)
            .RequireAuthorization(AuthorizationPolicies.Preferences)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> GetDailyAsync(
        DateOnly? from,
        DateOnly? to,
        CloudDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (from is null
            || to is null
            || from > to
            || to.Value.DayNumber - from.Value.DayNumber + 1 > MaxRangeDays)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_range",
                $"Khoảng ngày phải hợp lệ và tối đa {MaxRangeDays} ngày.");
        }

        var familyId = httpContext.User.FamilyId();
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        var summaries = await db.DailySummaries
            .AsNoTracking()
            .Where(s => s.FamilyId == familyId
                && s.LocalDate >= from.Value
                && s.LocalDate <= to.Value)
            .OrderByDescending(s => s.UpdatedAtUtc)
            .ToListAsync(cancellationToken);

        var days = summaries
            .GroupBy(s => s.LocalDate)
            .OrderBy(group => group.Key)
            .Select(group => AggregateDay(group, family.TimeZoneId))
            .ToList();

        return Results.Ok(days);
    }

    private static async Task<IResult> ListSessionsAsync(
        DateOnly? from,
        DateOnly? to,
        int? limit,
        int? offset,
        CloudDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (from is null
            || to is null
            || from > to
            || to.Value.DayNumber - from.Value.DayNumber + 1 > MaxRangeDays)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_range",
                $"Khoảng ngày phải hợp lệ và tối đa {MaxRangeDays} ngày.");
        }

        if (limit is <= 0 or > MaxSessionPageSize)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_limit",
                $"Tham số limit phải nằm trong khoảng 1..{MaxSessionPageSize}.");
        }

        if (offset is < 0)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_offset",
                "Tham số offset không được âm.");
        }

        var effectiveLimit = limit ?? DefaultSessionPageSize;
        var effectiveOffset = offset ?? 0;

        var familyId = httpContext.User.FamilyId();
        var baseQuery = db.SessionReports
            .AsNoTracking()
            .Where(r => r.FamilyId == familyId
                && r.LocalDate >= from.Value
                && r.LocalDate <= to.Value);

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var reports = await baseQuery
            .OrderByDescending(r => r.StartedAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip(effectiveOffset)
            .Take(effectiveLimit)
            .Select(r => new
            {
                Report = r,
                AppCount = db.SessionReportActivities.Count(
                    a => a.SessionReportId == r.Id && a.Kind == EntityActivityKind.App),
                WebsiteCount = db.SessionReportActivities.Count(
                    a => a.SessionReportId == r.Id && a.Kind == EntityActivityKind.Website),
            })
            .ToListAsync(cancellationToken);

        httpContext.Response.Headers["X-Total-Count"] = totalCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        httpContext.Response.Headers["X-Has-More"] = (effectiveOffset + reports.Count < totalCount) ? "true" : "false";

        if (reports.Count == 0)
        {
            return Results.Ok(new List<SessionReportSummaryDto>());
        }

        var pageReportIds = reports.Select(item => item.Report.Id).ToList();
        var activities = await db.SessionReportActivities
            .AsNoTracking()
            .Where(a => pageReportIds.Contains(a.SessionReportId))
            .OrderBy(a => a.SessionReportId)
            .ThenBy(a => a.Kind)
            .ThenBy(a => a.Ordinal)
            .Select(a => new { a.SessionReportId, a.Kind, a.Name })
            .ToListAsync(cancellationToken);

        var appNames = activities
            .Where(a => a.Kind == EntityActivityKind.App)
            .GroupBy(a => a.SessionReportId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(a => a.Name)
                    .ToList());
        var websiteNames = activities
            .Where(a => a.Kind == EntityActivityKind.Website)
            .GroupBy(a => a.SessionReportId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(a => a.Name)
                    .ToList());

        return Results.Ok(reports
            .Select(item => new SessionReportSummaryDto(
                item.Report.Id,
                item.Report.SessionId,
                item.Report.LocalDate,
                item.Report.StartedAtUtc,
                item.Report.EndedAtUtc,
                MapStatus(item.Report.Status),
                MapTrigger(item.Report.Trigger),
                item.Report.TrackedSeconds,
                item.AppCount,
                item.WebsiteCount,
                item.Report.AppsTruncated,
                item.Report.WebsitesTruncated,
                appNames.GetValueOrDefault(item.Report.Id, []),
                websiteNames.GetValueOrDefault(item.Report.Id, []),
                item.Report.YawnCount,
                item.Report.DrowsySeconds,
                item.Report.GazeDistractedSeconds))
            .ToList());
    }

    private static async Task<IResult> GetSessionAsync(
        Guid sessionId,
        CloudDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var familyId = httpContext.User.FamilyId();
        var report = await db.SessionReports
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.FamilyId == familyId && r.SessionId == sessionId,
                cancellationToken);
        if (report is null)
        {
            return ApiResults.NotFound();
        }

        var activities = await db.SessionReportActivities
            .AsNoTracking()
            .Where(a => a.SessionReportId == report.Id)
            .OrderBy(a => a.Kind)
            .ThenBy(a => a.Ordinal)
            .ToListAsync(cancellationToken);

        return Results.Ok(new SessionReportDetailDto(
            report.Id,
            report.SessionId,
            report.LocalDate,
            report.StartedAtUtc,
            report.EndedAtUtc,
            MapStatus(report.Status),
            MapTrigger(report.Trigger),
            report.TrackedSeconds,
            report.AppsTruncated,
            report.WebsitesTruncated,
            MapItems(activities, EntityActivityKind.App),
            MapItems(activities, EntityActivityKind.Website),
            report.YawnCount,
            report.DrowsySeconds,
            report.GazeDistractedSeconds));
    }

    private static async Task<IResult> DeleteSessionAsync(
        Guid sessionId,
        CloudDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var familyId = httpContext.User.FamilyId();
        var report = await db.SessionReports
            .FirstOrDefaultAsync(
                r => r.FamilyId == familyId && r.SessionId == sessionId,
                cancellationToken);
        if (report is null)
        {
            return ApiResults.NotFound();
        }

        db.SessionReports.Remove(report);
        db.CloudAuditLogs.Add(CloudAudit.Create(
            familyId,
            httpContext.User.DeviceId(),
            "SessionReportDeleted",
            DateTimeOffset.UtcNow,
            new { sessionId }));

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static IReadOnlyList<SessionReportItemDto> MapItems(
        IReadOnlyList<SessionReportActivity> activities,
        EntityActivityKind kind) =>
        activities
            .Where(a => a.Kind == kind)
            .Select(a => new SessionReportItemDto(a.Name, a.Seconds))
            .ToList();

    private static ContractReportStatus MapStatus(EntityReportStatus status) => status switch
    {
        EntityReportStatus.Completed => ContractReportStatus.Completed,
        EntityReportStatus.Aborted => ContractReportStatus.Aborted,
        EntityReportStatus.Interrupted => ContractReportStatus.Interrupted,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static ContractReportTrigger MapTrigger(EntityReportTrigger trigger) => trigger switch
    {
        EntityReportTrigger.Manual => ContractReportTrigger.Manual,
        EntityReportTrigger.Schedule => ContractReportTrigger.Schedule,
        EntityReportTrigger.Recovery => ContractReportTrigger.Recovery,
        _ => throw new ArgumentOutOfRangeException(nameof(trigger)),
    };

    public static DailySummaryDto AggregateDay(
        IGrouping<DateOnly, EduFocus.Cloud.Data.Entities.DailySummary> group,
        string timeZoneId)
    {
        var list = group.ToList();
        if (list.Count == 1)
        {
            var single = list[0];
            return new DailySummaryDto(
                single.LocalDate,
                timeZoneId,
                single.UpdatedAtUtc,
                single.SessionsCount,
                single.ActiveSeconds,
                single.StudySeconds,
                single.IdleSeconds,
                single.OnlineClassSeconds,
                single.MonitoringEligibleSeconds,
                single.MonitoredSeconds,
                single.FocusedSeconds,
                single.DistractedSeconds,
                single.AbsentSeconds,
                single.DrowsySeconds,
                single.BlockedAttempts,
                single.AttentionPercent is { } ap ? Math.Clamp(ap, 0.0, 100.0) : null,
                single.CoveragePercent is { } cp ? Math.Clamp(cp, 0.0, 100.0) : null,
                single.YawnCount,
                single.GazeDistractedSeconds);
        }

        var updatedAtUtc = list.Max(s => s.UpdatedAtUtc);
        var sessionsCount = list.Sum(s => s.SessionsCount);
        var activeSeconds = list.Sum(s => s.ActiveSeconds);
        var studySeconds = list.Sum(s => s.StudySeconds);
        var idleSeconds = list.Sum(s => s.IdleSeconds);
        var onlineClassSeconds = list.Sum(s => s.OnlineClassSeconds);
        var monitoringEligibleSeconds = list.Sum(s => s.MonitoringEligibleSeconds);
        var monitoredSeconds = list.Sum(s => s.MonitoredSeconds);
        var focusedSeconds = list.Sum(s => s.FocusedSeconds);
        var distractedSeconds = list.Sum(s => s.DistractedSeconds);
        var absentSeconds = list.Sum(s => s.AbsentSeconds);
        var drowsySeconds = list.Sum(s => s.DrowsySeconds);
        var yawnCount = list.Sum(s => s.YawnCount);
        var gazeDistractedSeconds = list.Sum(s => s.GazeDistractedSeconds);
        var blockedAttempts = list.Sum(s => s.BlockedAttempts);

        double? attentionPercent = monitoredSeconds > 0
            ? Math.Clamp(Math.Round((focusedSeconds * 100.0) / monitoredSeconds, 1), 0.0, 100.0)
            : null;
        double? coveragePercent = monitoringEligibleSeconds > 0
            ? Math.Clamp(Math.Round((monitoredSeconds * 100.0) / monitoringEligibleSeconds, 1), 0.0, 100.0)
            : null;

        return new DailySummaryDto(
            group.Key,
            timeZoneId,
            updatedAtUtc,
            sessionsCount,
            activeSeconds,
            studySeconds,
            idleSeconds,
            onlineClassSeconds,
            monitoringEligibleSeconds,
            monitoredSeconds,
            focusedSeconds,
            distractedSeconds,
            absentSeconds,
            drowsySeconds,
            blockedAttempts,
            attentionPercent,
            coveragePercent,
            yawnCount,
            gazeDistractedSeconds);
    }
}
