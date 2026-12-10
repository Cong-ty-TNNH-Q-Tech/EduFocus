using EduFocus.Cloud.Api.Sync;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data.Entities;
using SyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Api.Push;

public sealed record PlannedNotification(
    NotificationCategory Category,
    string DedupeKey,
    DateOnly LocalDate,
    Guid? ReferenceId = null);

public static class NotificationPlanner
{
    public const int MaxDedupeKeyLength = 160;

    public static PlannedNotification? ForAlert(ValidatedSyncEvent validated, string clientEventId) =>
        validated.Type switch
        {
            SyncEventType.AttentionAlert => Attention(validated.AttentionAlert!, clientEventId),
            SyncEventType.ProtectionOff => ProtectionOff(validated.ProtectionOff!, clientEventId),
            SyncEventType.SecurityAlert => SecurityAlert(validated.SecurityAlert!, clientEventId),
            SyncEventType.BlockedAttempt => BlockedAttempt(validated.BlockedAttempt!, clientEventId),
            SyncEventType.ActivityEvent => Activity(validated.ActivityEvent!),
            _ => null,
        };

    public static PlannedNotification Activity(ActivityEventPayload payload) =>
        new(
            NotificationCategory.ActivityAlert,
            Truncate($"activity_alert:{payload.ObservedAtUtc.UtcDateTime:yyyyMMddHHmm}"),
            payload.LocalDate);

    public static PlannedNotification SessionReport(
        DateOnly localDate,
        Guid sessionId,
        Guid referenceId) =>
        new(
            NotificationCategory.SessionActivityReport,
            Truncate($"session_report:{sessionId:N}"),
            localDate,
            referenceId);

    public static PlannedNotification DailySummary(DateOnly localDate) =>
        new(
            NotificationCategory.DailySummary,
            Truncate($"daily_summary:{localDate:yyyyMMdd}"),
            localDate);

    private static PlannedNotification Attention(AttentionAlertPayload payload, string clientEventId) =>
        new(
            NotificationCategory.AttentionAlert,
            Truncate($"attention_alert:{ContractName(payload.Kind)}:{clientEventId}"),
            payload.LocalDate);

    private static PlannedNotification ProtectionOff(
        ProtectionOffPayload payload,
        string clientEventId) =>
        new(
            NotificationCategory.ProtectionOff,
            Truncate($"protection_off:{ContractName(payload.Source)}:{clientEventId}"),
            payload.LocalDate);

    private static PlannedNotification SecurityAlert(SecurityAlertPayload payload, string clientEventId) =>
        new(
            NotificationCategory.SecurityAlert,
            Truncate($"security_alert:{ContractName(payload.Kind)}:{clientEventId}"),
            payload.LocalDate);

    private static PlannedNotification BlockedAttempt(
        BlockedAttemptPayload payload,
        string clientEventId) =>
        new(
            NotificationCategory.BlockedAttempt,
            Truncate($"blocked_attempt:{clientEventId}"),
            payload.LocalDate);

    private static string Truncate(string key) =>
        key.Length <= MaxDedupeKeyLength ? key : key[..MaxDedupeKeyLength];

    private static string ContractName(AttentionAlertKind kind) => kind switch
    {
        AttentionAlertKind.Distracted => "distracted",
        AttentionAlertKind.Absent => "absent",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string ContractName(ProtectionOffSource source) => source switch
    {
        ProtectionOffSource.Parent => "parent",
        ProtectionOffSource.Schedule => "schedule",
        ProtectionOffSource.Exit => "exit",
        ProtectionOffSource.Remote => "remote",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private static string ContractName(SecurityAlertKind kind) => kind switch
    {
        SecurityAlertKind.ClockJump => "clock_jump",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
