using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.Tests.TestSupport;

internal sealed class FakeParentDataService : IParentDataService
{
    public List<(DateOnly From, DateOnly To)> DailyRequests { get; } = [];

    public List<(int Limit, string? Before)> NotificationRequests { get; } = [];

    public List<Guid> NotificationDetailRequests { get; } = [];

    public List<(DateOnly From, DateOnly To)> SessionReportRequests { get; } = [];

    public List<Guid> SessionReportDetailRequests { get; } = [];

    public List<Guid> DeletedSessionReports { get; } = [];

    public List<UpdateNotificationPreferencesRequest> PreferenceUpdates { get; } = [];

    public List<Guid?> ProtectionStateRequests { get; } = [];

    public List<CreateCommandRequest> CreatedCommands { get; } = [];

    public List<Guid> PolledCommands { get; } = [];

    public Exception? DailyError { get; set; }

    public Exception? ProtectionStateError { get; set; }

    public Exception? CreateCommandError { get; set; }

    public Exception? GetCommandError { get; set; }

    public Exception? NotificationsError { get; set; }

    public Exception? PreferencesError { get; set; }

    public Exception? UpdatePreferencesError { get; set; }

    public Exception? NotificationDetailError { get; set; }

    public Exception? SessionReportListError { get; set; }

    public Exception? SessionReportDetailError { get; set; }

    public Exception? DeleteSessionReportError { get; set; }

    public NotificationDto? NotificationDetailResult { get; set; }

    public IReadOnlyList<SessionReportSummaryDto> SessionReportSummaries { get; set; } = [];

    public SessionReportDetailDto? SessionReportDetailResult { get; set; }

    public Func<Guid, Task<SessionReportDetailDto>>? SessionReportDetailHandler { get; set; }

    public IReadOnlyList<DailySummaryDto> DailyResult { get; set; } = [];

    public Func<DateOnly, DateOnly, CancellationToken, Task<IReadOnlyList<DailySummaryDto>>>? DailyHandler { get; set; }

    public List<NotificationListResponse> NotificationPages { get; } = [];

    public Func<int, string?, CancellationToken, Task<NotificationListResponse>>? NotificationsHandler { get; set; }

    public NotificationPreferencesDto PreferencesResult { get; set; } = DefaultPreferences();

    public NotificationPreferencesDto? UpdatePreferencesResult { get; set; }

    public ProtectionStateDto? ProtectionStateResult { get; set; }

    public Func<Guid?, Task<ProtectionStateDto?>>? ProtectionStateHandler { get; set; }

    public CommandDto? CreateCommandResult { get; set; }

    public Func<CreateCommandRequest, Task<CommandDto>>? CreateCommandHandler { get; set; }

    public Queue<CommandDto> PollCommandSequence { get; } = [];

    public Func<Guid, Task<CommandDto>>? GetCommandHandler { get; set; }

    public Task<IReadOnlyList<DailySummaryDto>> GetDailyAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        DailyRequests.Add((from, to));
        if (DailyHandler is not null)
            return DailyHandler(from, to, cancellationToken);

        return DailyError is null
            ? Task.FromResult(DailyResult)
            : Task.FromException<IReadOnlyList<DailySummaryDto>>(DailyError);
    }

    public Task<NotificationListResponse> GetNotificationsAsync(
        int limit,
        string? before,
        CancellationToken cancellationToken = default)
    {
        NotificationRequests.Add((limit, before));
        if (NotificationsHandler is not null)
            return NotificationsHandler(limit, before, cancellationToken);
        if (NotificationsError is not null)
            return Task.FromException<NotificationListResponse>(NotificationsError);

        var page = NotificationPages.Count == 0
            ? new NotificationListResponse([], null)
            : NotificationPages[Math.Min(NotificationRequests.Count - 1, NotificationPages.Count - 1)];
        return Task.FromResult(page);
    }

    public Task<NotificationDto> GetNotificationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        NotificationDetailRequests.Add(id);
        return NotificationDetailError is null
            ? Task.FromResult(NotificationDetailResult
                ?? throw new InvalidOperationException("NotificationDetailResult is not set."))
            : Task.FromException<NotificationDto>(NotificationDetailError);
    }

    public Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        SessionReportRequests.Add((from, to));
        return SessionReportListError is null
            ? Task.FromResult(SessionReportSummaries)
            : Task.FromException<IReadOnlyList<SessionReportSummaryDto>>(SessionReportListError);
    }

    public Task<IReadOnlyList<SessionReportSummaryDto>> GetSessionReportsPageAsync(
        DateOnly from,
        DateOnly to,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        SessionReportRequests.Add((from, to));
        if (SessionReportListError is not null)
            return Task.FromException<IReadOnlyList<SessionReportSummaryDto>>(SessionReportListError);

        IReadOnlyList<SessionReportSummaryDto> page = SessionReportSummaries
            .Skip(offset)
            .Take(limit)
            .ToList();
        return Task.FromResult(page);
    }

    public Task<SessionReportDetailDto> GetSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        SessionReportDetailRequests.Add(sessionId);
        if (SessionReportDetailError is not null)
            return Task.FromException<SessionReportDetailDto>(SessionReportDetailError);
        if (SessionReportDetailHandler is not null)
            return SessionReportDetailHandler(sessionId);

        return Task.FromResult(SessionReportDetailResult
            ?? throw new InvalidOperationException("SessionReportDetailResult is not set."));
    }

    public Task DeleteSessionReportAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        if (DeleteSessionReportError is not null)
            return Task.FromException(DeleteSessionReportError);

        DeletedSessionReports.Add(sessionId);
        return Task.CompletedTask;
    }

    public Task<NotificationPreferencesDto> GetPreferencesAsync(
        CancellationToken cancellationToken = default) =>
        PreferencesError is null
            ? Task.FromResult(PreferencesResult)
            : Task.FromException<NotificationPreferencesDto>(PreferencesError);

    public Task<NotificationPreferencesDto> UpdatePreferencesAsync(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        PreferenceUpdates.Add(request);
        if (UpdatePreferencesError is not null)
            return Task.FromException<NotificationPreferencesDto>(UpdatePreferencesError);

        return Task.FromResult(UpdatePreferencesResult ?? new NotificationPreferencesDto(
            request.AttentionAlert,
            request.DailySummary,
            request.ProtectionOff,
            request.SecurityAlert,
            request.QuietStartMinutes,
            request.QuietEndMinutes,
            request.DailySummaryMinutes,
            request.TimeZoneId,
            request.SecurityAlertBypassQuietHours,
            request.BlockedAttempt,
            request.ActivityAlert,
            request.SessionActivityReport));
    }

    public Task<ProtectionStateDto?> GetProtectionStateAsync(
        Guid? deviceId = null,
        CancellationToken cancellationToken = default)
    {
        ProtectionStateRequests.Add(deviceId);
        if (ProtectionStateError is not null)
            return Task.FromException<ProtectionStateDto?>(ProtectionStateError);
        if (ProtectionStateHandler is not null)
            return ProtectionStateHandler(deviceId);

        return Task.FromResult(ProtectionStateResult);
    }

    public Task<CommandDto> CreateCommandAsync(
        CreateCommandRequest request,
        CancellationToken cancellationToken = default)
    {
        CreatedCommands.Add(request);
        if (CreateCommandError is not null)
            return Task.FromException<CommandDto>(CreateCommandError);
        if (CreateCommandHandler is not null)
            return CreateCommandHandler(request);

        return Task.FromResult(CreateCommandResult ?? new CommandDto(
            Guid.NewGuid(),
            request.TargetDeviceId,
            Guid.NewGuid(),
            request.Kind,
            RemoteCommandStatus.Pending,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5)));
    }

    public Task<CommandDto> GetCommandAsync(
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        PolledCommands.Add(commandId);
        if (GetCommandError is not null)
            return Task.FromException<CommandDto>(GetCommandError);
        if (GetCommandHandler is not null)
            return GetCommandHandler(commandId);
        if (PollCommandSequence.Count > 0)
            return Task.FromResult(PollCommandSequence.Dequeue());

        throw new InvalidOperationException("No PollCommandSequence or GetCommandHandler configured.");
    }

    public static NotificationPreferencesDto DefaultPreferences() =>
        new(
            true,
            true,
            true,
            true,
            22 * 60,
            6 * 60,
            20 * 60 + 30,
            "Asia/Ho_Chi_Minh",
            true,
            true,
            true,
            true);
}

internal static class TestSummaries
{
    public static readonly DateTimeOffset GeneratedAt =
        new(2026, 11, 17, 10, 30, 0, TimeSpan.Zero);

    public static DailySummaryDto Daily(
        DateOnly date,
        long studySeconds = 8100,
        long activeSeconds = 9000,
        long onlineClassSeconds = 1800,
        int sessions = 3,
        int blocked = 2,
        double? attention = 82.5,
        double? coverage = 96) =>
        new(
            date,
            "Asia/Ho_Chi_Minh",
            GeneratedAt,
            sessions,
            activeSeconds,
            studySeconds,
            600,
            onlineClassSeconds,
            7200,
            6900,
            5700,
            900,
            300,
            100,
            blocked,
            attention,
            coverage);

    public static SessionReportSummaryDto Session(
        DateOnly date,
        DateTimeOffset? startedAtUtc = null,
        int trackedSeconds = 900,
        SessionReportStatus status = SessionReportStatus.Completed,
        int appCount = 3,
        int websiteCount = 2,
        bool appsTruncated = false,
        bool websitesTruncated = false,
        Guid? reportId = null,
        Guid? sessionId = null,
        IReadOnlyList<string>? appNames = null,
        IReadOnlyList<string>? websiteNames = null)
    {
        var started = startedAtUtc
            ?? new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
        var apps = appNames ?? new[] { "Code.exe", "Chrome", "Zalo" };
        var websites = websiteNames ?? new[] { "youtube.com", "google.com" };
        return new SessionReportSummaryDto(
            reportId ?? Guid.NewGuid(),
            sessionId ?? Guid.NewGuid(),
            date,
            started,
            started.AddSeconds(trackedSeconds),
            status,
            SessionReportTrigger.Manual,
            trackedSeconds,
            appCount,
            websiteCount,
            appsTruncated,
            websitesTruncated,
            apps,
            websites);
    }
}

internal static class TestNotifications
{
    public static NotificationDto Notification(
        NotificationKind kind = NotificationKind.DailySummary,
        NotificationDeliveryStatus status = NotificationDeliveryStatus.Sent,
        DateTimeOffset? createdAt = null,
        Guid? referenceId = null) =>
        new(
            Guid.NewGuid(),
            kind,
            status,
            createdAt ?? new DateTimeOffset(2026, 11, 17, 10, 30, 0, TimeSpan.Zero),
            null,
            referenceId);
}
