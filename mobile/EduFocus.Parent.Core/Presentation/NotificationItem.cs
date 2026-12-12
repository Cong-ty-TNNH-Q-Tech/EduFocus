using EduFocus.Cloud.Contracts.Notifications;

namespace EduFocus.Parent.Core.Presentation;

public sealed class NotificationItem
{
    public NotificationItem(NotificationDto notification, TimeZoneInfo timeZone)
    {
        Id = notification.Id;
        CategoryText = notification.Category switch
        {
            NotificationKind.DailySummary => "Tổng kết ngày",
            NotificationKind.AttentionAlert => "Cảnh báo tập trung",
            NotificationKind.ProtectionOff => "Bảo vệ tạm tắt",
            NotificationKind.SecurityAlert => "Cảnh báo bảo mật",
            NotificationKind.BlockedAttempt => "Truy cập bị chặn",
            NotificationKind.ActivityAlert => "Hoạt động trong phiên học",
            NotificationKind.SessionActivityReport => "Báo cáo phiên học",
            _ => "Thông báo",
        };
        Category = notification.Category;
        ReferenceId = notification.ReferenceId;
        Reason = notification.Reason;
        ReasonDetailText = notification.Category == NotificationKind.AttentionAlert
            ? notification.Reason switch
            {
                "frequent_yawning" => "Dấu hiệu ngáp liên tiếp — có thể gợi ý nghỉ giải lao ngắn.",
                "drowsy_eyes" => "Dấu hiệu mỏi mắt hoặc buồn ngủ — có thể gợi ý nghỉ mắt 20 giây.",
                "gaze_off_screen" => "Ánh mắt rời màn hình học tập kéo dài.",
                _ => string.Empty,
            }
            : string.Empty;
        TimeText = VietnameseFormat.DateTimeLocal(notification.CreatedAtUtc, timeZone);
        StatusText = notification.Status switch
        {
            NotificationDeliveryStatus.Pending => "Đang chờ gửi",
            NotificationDeliveryStatus.Sent => "Đã gửi",
            NotificationDeliveryStatus.Suppressed => "Bị tạm hoãn",
            NotificationDeliveryStatus.Failed => "Gửi lỗi",
            _ => string.Empty,
        };
    }

    public Guid Id { get; }

    public NotificationKind Category { get; }

    public Guid? ReferenceId { get; }

    public string? Reason { get; }

    public string ReasonDetailText { get; }

    public bool HasReasonDetail => ReasonDetailText.Length > 0;

    public bool CanOpenReport =>
        Category == NotificationKind.SessionActivityReport && ReferenceId is not null;

    public string CategoryText { get; }

    public string TimeText { get; }

    public string StatusText { get; }
}
