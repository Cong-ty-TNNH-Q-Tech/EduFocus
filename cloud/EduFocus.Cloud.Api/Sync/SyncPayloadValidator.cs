using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Cloud.Api.Sync;

public sealed record ValidatedSyncEvent(
    SyncEventType Type,
    DailySummaryPayload? DailySummary = null,
    AttentionAlertPayload? AttentionAlert = null,
    ProtectionOffPayload? ProtectionOff = null,
    SecurityAlertPayload? SecurityAlert = null,
    BlockedAttemptPayload? BlockedAttempt = null,
    ActivityEventPayload? ActivityEvent = null,
    SessionActivityReportPayload? SessionActivityReport = null,
    ProtectionStatePayload? ProtectionState = null);

public readonly record struct SyncValidationResult(
    ValidatedSyncEvent? Value,
    string? Code,
    string? Message)
{
    public bool IsValid => Value is not null;

    public static SyncValidationResult Valid(ValidatedSyncEvent value) => new(value, null, null);

    public static SyncValidationResult Invalid(string code, string message) => new(null, code, message);
}

public static class SyncPayloadValidator
{
    public const int MaxClientEventIdLength = 64;
    public const int MinAttentionDurationSeconds = 60;
    public const int AlertLocalDatePastDays = 7;
    public const int ReportLocalDatePastDays = 32;
    public const int MaxActivityNameLength = 128;
    public const int MaxActivityItems = 100;
    public const int MaxSessionTrackedSeconds = 172800;
    public const int MaxDailyYawnCount = 10000;
    public const int MaxYawnWindowCount = 200;
    private const int MaxDailySeconds = 86400;
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions StrictOptions = new(ApiJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Dictionary<SyncEventType, string[]> AllowedFields = new()
    {
        [SyncEventType.DailySummary] =
        [
            "localDate", "timeZoneId", "generatedAtUtc", "sessionsCount", "activeSeconds",
            "studySeconds", "idleSeconds", "onlineClassSeconds", "monitoringEligibleSeconds",
            "monitoredSeconds", "focusedSeconds", "distractedSeconds", "absentSeconds",
            "drowsySeconds", "yawnCount", "gazeDistractedSeconds", "blockedAttempts",
            "attentionPercent", "coveragePercent",
        ],
        [SyncEventType.AttentionAlert] =
            ["kind", "localDate", "startedAtUtc", "durationSeconds", "reason", "yawnCount10m"],
        [SyncEventType.ProtectionOff] = ["source", "localDate"],
        [SyncEventType.SecurityAlert] = ["kind", "localDate"],
        [SyncEventType.BlockedAttempt] = ["localDate"],
        [SyncEventType.ActivityEvent] =
            ["sessionId", "localDate", "kind", "name", "category", "observedAtUtc"],
        [SyncEventType.SessionActivityReport] =
        [
            "sessionId", "localDate", "startedAtUtc", "endedAtUtc", "status", "trigger",
            "trackedSeconds", "apps", "websites", "appsTruncated", "websitesTruncated",
            "yawnCount", "drowsySeconds", "gazeDistractedSeconds",
        ],
        [SyncEventType.ProtectionState] =
        [
            "enabled", "source", "scheduleOverrideUntilUtc", "changedAtUtc", "localDate",
        ],
    };

    private static readonly Dictionary<SyncEventType, string[]> RequiredFields = new()
    {
        [SyncEventType.DailySummary] = ["localDate", "generatedAtUtc"],
        [SyncEventType.AttentionAlert] = ["kind", "localDate", "startedAtUtc", "durationSeconds"],
        [SyncEventType.ProtectionOff] = ["source", "localDate"],
        [SyncEventType.SecurityAlert] = ["kind", "localDate"],
        [SyncEventType.BlockedAttempt] = ["localDate"],
        [SyncEventType.ActivityEvent] =
            ["sessionId", "localDate", "kind", "name", "category", "observedAtUtc"],
        [SyncEventType.SessionActivityReport] =
        [
            "sessionId", "localDate", "startedAtUtc", "endedAtUtc", "status", "trigger",
            "trackedSeconds", "apps", "websites",
        ],
        [SyncEventType.ProtectionState] =
        [
            "enabled", "source", "changedAtUtc", "localDate",
        ],
    };

    public static SyncValidationResult Validate(SyncEventDto? dto, DateTimeOffset? nowUtc = null)
    {
        var now = nowUtc ?? DateTimeOffset.UtcNow;

        if (dto is null)
        {
            return SyncValidationResult.Invalid("invalid_event", "Sự kiện không hợp lệ.");
        }

        var clientEventId = dto.ClientEventId?.Trim();
        if (string.IsNullOrWhiteSpace(clientEventId)
            || clientEventId.Length > MaxClientEventIdLength
            || clientEventId.Any(char.IsControl))
        {
            return SyncValidationResult.Invalid("invalid_event", "Mã sự kiện không hợp lệ.");
        }

        var minOccurredAt = dto.Type switch
        {
            SyncEventType.DailySummary => now.AddDays(-32),
            SyncEventType.SessionActivityReport => now.AddDays(-(ReportLocalDatePastDays + 1)),
            _ => now.AddDays(-(AlertLocalDatePastDays + 1)),
        };
        if (dto.OccurredAtUtc < minOccurredAt || dto.OccurredAtUtc > now + MaxFutureSkew)
        {
            return SyncValidationResult.Invalid("invalid_event", "Thời điểm sự kiện không hợp lệ.");
        }

        if (!Enum.IsDefined(dto.Type) || !AllowedFields.TryGetValue(dto.Type, out var allowedFields))
        {
            return SyncValidationResult.Invalid("invalid_event", "Loại sự kiện không hợp lệ.");
        }

        if (dto.Payload.ValueKind != JsonValueKind.Object)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Payload phải là một object.");
        }

        foreach (var property in dto.Payload.EnumerateObject())
        {
            if (!allowedFields.Contains(property.Name, StringComparer.Ordinal))
            {
                return SyncValidationResult.Invalid(
                    "unknown_field",
                    $"Payload chứa trường không được phép: {property.Name}.");
            }
        }

        foreach (var required in RequiredFields[dto.Type])
        {
            if (!dto.Payload.TryGetProperty(required, out _))
            {
                return SyncValidationResult.Invalid(
                    "invalid_payload",
                    $"Payload thiếu trường bắt buộc: {required}.");
            }
        }

        try
        {
            return dto.Type switch
            {
                SyncEventType.DailySummary => ValidateDailySummary(dto.Payload, now),
                SyncEventType.AttentionAlert => ValidateAttentionAlert(dto.Payload, now),
                SyncEventType.ProtectionOff => ValidateProtectionOff(dto.Payload, now),
                SyncEventType.SecurityAlert => ValidateSecurityAlert(dto.Payload, now),
                SyncEventType.BlockedAttempt => ValidateBlockedAttempt(dto.Payload, now),
                SyncEventType.ActivityEvent => ValidateActivityEvent(dto.Payload, now),
                SyncEventType.SessionActivityReport => ValidateSessionActivityReport(dto.Payload, now),
                SyncEventType.ProtectionState => ValidateProtectionState(dto.Payload, now),
                _ => SyncValidationResult.Invalid("invalid_event", "Loại sự kiện không hợp lệ."),
            };
        }
        catch (JsonException)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Payload không đúng định dạng.");
        }
    }

    private static SyncValidationResult ValidateDailySummary(JsonElement payload, DateTimeOffset now)
    {
        var summary = payload.Deserialize<DailySummaryPayload>(StrictOptions);
        if (summary is null)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Payload không đúng định dạng.");
        }

        if (summary.GeneratedAtUtc < now.AddDays(-32) || summary.GeneratedAtUtc > now + MaxFutureSkew)
        {
            return SyncValidationResult.Invalid("invalid_payload", "generatedAtUtc không hợp lệ.");
        }

        if (summary.SessionsCount < 0
            || summary.BlockedAttempts < 0
            || summary.YawnCount is < 0 or > MaxDailyYawnCount)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Bộ đếm không hợp lệ.");
        }

        long[] seconds =
        [
            summary.ActiveSeconds, summary.StudySeconds, summary.IdleSeconds,
            summary.OnlineClassSeconds, summary.MonitoringEligibleSeconds, summary.MonitoredSeconds,
            summary.FocusedSeconds, summary.DistractedSeconds, summary.AbsentSeconds,
            summary.DrowsySeconds, summary.GazeDistractedSeconds,
        ];
        if (seconds.Any(value => value < 0 || value > MaxDailySeconds))
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                "Số giây phải nằm trong khoảng 0–86400.");
        }

        if (summary.FocusedSeconds > summary.MonitoredSeconds
            || summary.MonitoredSeconds > summary.MonitoringEligibleSeconds)
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                "FocusedSeconds không được vượt quá MonitoredSeconds và MonitoredSeconds không được vượt quá MonitoringEligibleSeconds.");
        }

        if (IsInvalidPercent(summary.AttentionPercent) || IsInvalidPercent(summary.CoveragePercent))
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                "Phần trăm phải nằm trong khoảng 0–100 hoặc null.");
        }

        if (summary.TimeZoneId is { } timeZoneId)
        {
            if (timeZoneId.Length > 64 || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            {
                return SyncValidationResult.Invalid(
                    "invalid_time_zone",
                    "Múi giờ không hợp lệ.");
            }
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.DailySummary,
            DailySummary: summary));
    }

    private static SyncValidationResult ValidateAttentionAlert(JsonElement payload, DateTimeOffset now)
    {
        var alert = payload.Deserialize<AttentionAlertPayload>(StrictOptions);
        if (alert is null)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Payload không đúng định dạng.");
        }

        if (!Enum.IsDefined(alert.Kind))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Loại cảnh báo không hợp lệ.");
        }

        if (!IsLocalDateInRange(alert.LocalDate, now))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        if (alert.StartedAtUtc < now.AddDays(-(AlertLocalDatePastDays + 1)) || alert.StartedAtUtc > now + MaxFutureSkew)
        {
            return SyncValidationResult.Invalid("invalid_payload", "startedAtUtc không hợp lệ.");
        }

        if (alert.DurationSeconds < MinAttentionDurationSeconds)
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                "Cảnh báo chú ý phải kéo dài ít nhất 60 giây.");
        }

        if (alert.DurationSeconds > MaxDailySeconds)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Thời lượng không hợp lệ.");
        }

        if (alert.Reason is not null && !AttentionAlertReasons.IsAllowed(alert.Reason))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Mã nguyên nhân cảnh báo không hợp lệ.");
        }

        if (alert.YawnCount10m is < 0 or > MaxYawnWindowCount)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Số lần ngáp trong cửa sổ 10 phút không hợp lệ.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.AttentionAlert,
            AttentionAlert: alert));
    }

    private static SyncValidationResult ValidateProtectionOff(JsonElement payload, DateTimeOffset now)
    {
        var value = payload.Deserialize<ProtectionOffPayload>(StrictOptions);
        if (value is null || !Enum.IsDefined(value.Source))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Nguồn tắt bảo vệ không hợp lệ.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.ProtectionOff,
            ProtectionOff: value));
    }

    private static SyncValidationResult ValidateSecurityAlert(JsonElement payload, DateTimeOffset now)
    {
        var value = payload.Deserialize<SecurityAlertPayload>(StrictOptions);
        if (value is null || !Enum.IsDefined(value.Kind))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Loại cảnh báo an ninh không hợp lệ.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.SecurityAlert,
            SecurityAlert: value));
    }

    private static SyncValidationResult ValidateBlockedAttempt(JsonElement payload, DateTimeOffset now)
    {
        var value = payload.Deserialize<BlockedAttemptPayload>(StrictOptions);
        if (value is null)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Payload không đúng định dạng.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.BlockedAttempt,
            BlockedAttempt: value));
    }

    private static SyncValidationResult ValidateActivityEvent(JsonElement payload, DateTimeOffset now)
    {
        var value = payload.Deserialize<ActivityEventPayload>(StrictOptions);
        if (value is null
            || value.SessionId == Guid.Empty
            || !Enum.IsDefined(value.Kind)
            || !Enum.IsDefined(value.Category))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Sự kiện hoạt động không hợp lệ.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now, AlertLocalDatePastDays)
            || value.ObservedAtUtc < now.AddDays(-(AlertLocalDatePastDays + 1))
            || value.ObservedAtUtc > now + MaxFutureSkew)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Thời điểm hoạt động không hợp lệ.");
        }

        if (!IsValidActivityName(value.Name))
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                $"Tên ứng dụng/trang web phải có 1–{MaxActivityNameLength} ký tự.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.ActivityEvent,
            ActivityEvent: value));
    }

    private static SyncValidationResult ValidateSessionActivityReport(
        JsonElement payload,
        DateTimeOffset now)
    {
        var value = payload.Deserialize<SessionActivityReportPayload>(StrictOptions);
        if (value is null
            || value.SessionId == Guid.Empty
            || !Enum.IsDefined(value.Status)
            || !Enum.IsDefined(value.Trigger))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Báo cáo phiên không hợp lệ.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now, ReportLocalDatePastDays))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        if (value.StartedAtUtc > now + MaxFutureSkew
            || value.EndedAtUtc > now + MaxFutureSkew
            || value.EndedAtUtc <= value.StartedAtUtc
            || value.StartedAtUtc < now.AddDays(-(ReportLocalDatePastDays + 1)))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Thời gian phiên không hợp lệ.");
        }

        if (value.TrackedSeconds is < 0 or > MaxSessionTrackedSeconds
            || value.YawnCount is < 0 or > MaxDailyYawnCount
            || value.DrowsySeconds is < 0 or > MaxSessionTrackedSeconds
            || value.GazeDistractedSeconds is < 0 or > MaxSessionTrackedSeconds)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Thời lượng hoặc chỉ số chú ý của phiên không hợp lệ.");
        }

        if (!IsValidActivityItems(value.Apps) || !IsValidActivityItems(value.Websites))
        {
            return SyncValidationResult.Invalid(
                "invalid_payload",
                $"Danh sách hoạt động tối đa {MaxActivityItems} mục, tên không trùng và dài tối đa {MaxActivityNameLength} ký tự.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.SessionActivityReport,
            SessionActivityReport: value));
    }

    private static SyncValidationResult ValidateProtectionState(
        JsonElement payload,
        DateTimeOffset now)
    {
        var value = payload.Deserialize<ProtectionStatePayload>(StrictOptions);
        if (value is null || !Enum.IsDefined(value.Source))
        {
            return SyncValidationResult.Invalid("invalid_payload", "Trạng thái bảo vệ không hợp lệ.");
        }

        if (value.Enabled && value.Source == ProtectionStateSource.None)
        {
            return SyncValidationResult.Invalid("invalid_payload", "Nguồn bật bảo vệ không hợp lệ.");
        }

        if (!IsLocalDateInRange(value.LocalDate, now))
        {
            return SyncValidationResult.Invalid("invalid_payload", "localDate nằm ngoài khoảng hợp lệ.");
        }

        if (value.ChangedAtUtc.Year < 2020 || value.ChangedAtUtc > now + MaxFutureSkew)
        {
            return SyncValidationResult.Invalid("invalid_payload", "changedAtUtc không hợp lệ.");
        }

        if (value.ScheduleOverrideUntilUtc is { } overrideUntil
            && (overrideUntil.Year < 2020 || overrideUntil > now.AddDays(2)))
        {
            return SyncValidationResult.Invalid("invalid_payload", "scheduleOverrideUntilUtc không hợp lệ.");
        }

        return SyncValidationResult.Valid(new ValidatedSyncEvent(
            SyncEventType.ProtectionState,
            ProtectionState: value));
    }

    private static bool IsValidActivityItems(IReadOnlyList<SessionActivityItemDto>? items)
    {
        if (items is null || items.Count > MaxActivityItems)
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item is null
                || !IsValidActivityName(item.Name)
                || item.Seconds is < 0 or > MaxSessionTrackedSeconds
                || !names.Add(item.Name.Trim()))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidActivityName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length <= MaxActivityNameLength
        && !name.Any(char.IsControl);

    private static bool IsLocalDateInRange(
        DateOnly localDate,
        DateTimeOffset now,
        int pastDays = AlertLocalDatePastDays)
    {
        var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
        return localDate >= utcToday.AddDays(-pastDays)
            && localDate <= utcToday.AddDays(1);
    }

    private static bool IsInvalidPercent(double? value) => value is < 0 or > 100;
}
