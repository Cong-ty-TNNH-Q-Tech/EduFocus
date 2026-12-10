namespace EduFocus.Ports.Outbound.Cloud;

/// <summary>
/// Cloud event type slugs shared with the cloud contracts. Only these aggregate
/// event types may ever leave the device.
/// </summary>
public static class CloudEventTypes
{
    public const string DailySummary = "daily_summary";
    public const string AttentionAlert = "attention_alert";
    public const string ProtectionOff = "protection_off";
    public const string SecurityAlert = "security_alert";
    public const string BlockedAttempt = "blocked_attempt";
    public const string ActivityEvent = "activity_event";
    public const string SessionActivityReport = "session_activity_report";
    public const string ProtectionState = "protection_state";

    public static bool IsKnown(string? type) =>
        type is DailySummary
            or AttentionAlert
            or ProtectionOff
            or SecurityAlert
            or BlockedAttempt
            or ActivityEvent
            or SessionActivityReport
            or ProtectionState;

    /// <summary>Event types that disclose app or website names.</summary>
    public static bool RequiresActivitySharing(string? type) =>
        type is ActivityEvent or SessionActivityReport;
}
