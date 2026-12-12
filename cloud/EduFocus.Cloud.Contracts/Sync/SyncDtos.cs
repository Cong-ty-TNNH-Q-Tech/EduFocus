using System.Text.Json;
using System.Text.Json.Serialization;

namespace EduFocus.Cloud.Contracts.Sync;

[JsonConverter(typeof(JsonStringEnumConverter<SyncEventType>))]
public enum SyncEventType
{
    [JsonStringEnumMemberName("daily_summary")]
    DailySummary,

    [JsonStringEnumMemberName("attention_alert")]
    AttentionAlert,

    [JsonStringEnumMemberName("protection_off")]
    ProtectionOff,

    [JsonStringEnumMemberName("security_alert")]
    SecurityAlert,

    [JsonStringEnumMemberName("blocked_attempt")]
    BlockedAttempt,

    [JsonStringEnumMemberName("activity_event")]
    ActivityEvent,

    [JsonStringEnumMemberName("session_activity_report")]
    SessionActivityReport,

    [JsonStringEnumMemberName("protection_state")]
    ProtectionState,
}

[JsonConverter(typeof(JsonStringEnumConverter<ActivityEventKind>))]
public enum ActivityEventKind
{
    [JsonStringEnumMemberName("app")]
    App,

    [JsonStringEnumMemberName("website")]
    Website,
}

[JsonConverter(typeof(JsonStringEnumConverter<ActivityEventCategory>))]
public enum ActivityEventCategory
{
    [JsonStringEnumMemberName("study")]
    Study,

    [JsonStringEnumMemberName("distraction")]
    Distraction,

    [JsonStringEnumMemberName("neutral")]
    Neutral,

    [JsonStringEnumMemberName("unknown")]
    Unknown,
}

[JsonConverter(typeof(JsonStringEnumConverter<SessionReportStatus>))]
public enum SessionReportStatus
{
    [JsonStringEnumMemberName("completed")]
    Completed,

    [JsonStringEnumMemberName("aborted")]
    Aborted,

    [JsonStringEnumMemberName("interrupted")]
    Interrupted,
}

[JsonConverter(typeof(JsonStringEnumConverter<SessionReportTrigger>))]
public enum SessionReportTrigger
{
    [JsonStringEnumMemberName("manual")]
    Manual,

    [JsonStringEnumMemberName("schedule")]
    Schedule,

    [JsonStringEnumMemberName("recovery")]
    Recovery,
}

[JsonConverter(typeof(JsonStringEnumConverter<AttentionAlertKind>))]
public enum AttentionAlertKind
{
    [JsonStringEnumMemberName("distracted")]
    Distracted,

    [JsonStringEnumMemberName("absent")]
    Absent,

    [JsonStringEnumMemberName("drowsy")]
    Drowsy,
}

public static class AttentionAlertReasons
{
    public const string GazeOffScreen = "gaze_off_screen";
    public const string FrequentYawning = "frequent_yawning";
    public const string DrowsyEyes = "drowsy_eyes";

    public static bool IsAllowed(string? reason) =>
        reason is GazeOffScreen or FrequentYawning or DrowsyEyes;
}

[JsonConverter(typeof(JsonStringEnumConverter<ProtectionOffSource>))]
public enum ProtectionOffSource
{
    [JsonStringEnumMemberName("parent")]
    Parent,

    [JsonStringEnumMemberName("schedule")]
    Schedule,

    [JsonStringEnumMemberName("exit")]
    Exit,

    [JsonStringEnumMemberName("remote")]
    Remote,
}

[JsonConverter(typeof(JsonStringEnumConverter<ProtectionStateSource>))]
public enum ProtectionStateSource
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("manual")]
    Manual,

    [JsonStringEnumMemberName("schedule")]
    Schedule,

    [JsonStringEnumMemberName("remote")]
    Remote,
}

[JsonConverter(typeof(JsonStringEnumConverter<SecurityAlertKind>))]
public enum SecurityAlertKind
{
    [JsonStringEnumMemberName("clock_jump")]
    ClockJump,
}

[JsonConverter(typeof(JsonStringEnumConverter<SyncEventResultStatus>))]
public enum SyncEventResultStatus
{
    [JsonStringEnumMemberName("applied")]
    Applied,

    [JsonStringEnumMemberName("duplicate")]
    Duplicate,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

public sealed record SyncEventDto(
    string ClientEventId,
    SyncEventType Type,
    DateTimeOffset OccurredAtUtc,
    JsonElement Payload);

public sealed record SyncBatchRequest(IReadOnlyList<SyncEventDto> Events);

public sealed record SyncEventResult(
    string ClientEventId,
    SyncEventResultStatus Status,
    string? Code = null,
    string? Message = null);

public sealed record SyncBatchResponse(
    IReadOnlyList<SyncEventResult> Results,
    DateTimeOffset ServerTimeUtc);

public sealed record DailySummaryPayload(
    DateOnly LocalDate,
    string? TimeZoneId,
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

public sealed record AttentionAlertPayload(
    AttentionAlertKind Kind,
    DateOnly LocalDate,
    DateTimeOffset StartedAtUtc,
    int DurationSeconds,
    string? Reason = null,
    int? YawnCount10m = null);

public sealed record ProtectionOffPayload(ProtectionOffSource Source, DateOnly LocalDate);

public sealed record SecurityAlertPayload(SecurityAlertKind Kind, DateOnly LocalDate);

public sealed record BlockedAttemptPayload(DateOnly LocalDate);

public sealed record ActivityEventPayload(
    Guid SessionId,
    DateOnly LocalDate,
    ActivityEventKind Kind,
    string Name,
    ActivityEventCategory Category,
    DateTimeOffset ObservedAtUtc);

public sealed record SessionActivityItemDto(string Name, int Seconds);

public sealed record SessionActivityReportPayload(
    Guid SessionId,
    DateOnly LocalDate,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    SessionReportStatus Status,
    SessionReportTrigger Trigger,
    int TrackedSeconds,
    IReadOnlyList<SessionActivityItemDto> Apps,
    IReadOnlyList<SessionActivityItemDto> Websites,
    bool AppsTruncated,
    bool WebsitesTruncated,
    int YawnCount = 0,
    int DrowsySeconds = 0,
    int GazeDistractedSeconds = 0);

public sealed record ProtectionStatePayload(
    bool Enabled,
    ProtectionStateSource Source,
    DateTimeOffset ChangedAtUtc,
    DateOnly LocalDate,
    DateTimeOffset? ScheduleOverrideUntilUtc = null);
