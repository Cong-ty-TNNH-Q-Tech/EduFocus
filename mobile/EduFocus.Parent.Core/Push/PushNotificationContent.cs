namespace EduFocus.Parent.Core.Push;

public sealed record PushNotificationContent(string Title, string Body);

/// <summary>
/// Generic wording per backend type. Notification text never contains student
/// names, app names, domains or URLs; details stay behind the app.
/// </summary>
public static class PushNotificationContentFactory
{
    public static PushNotificationContent Create(PushNotificationType type, string? reason = null) => type switch
    {
        PushNotificationType.DailySummary => new PushNotificationContent(
            "Báo cáo ngày",
            "Báo cáo tổng hợp hoạt động học tập đã sẵn sàng. Mở ứng dụng để xem chi tiết."),
        PushNotificationType.AttentionAlert => CreateAttentionAlertContent(reason),
        PushNotificationType.ProtectionOff => new PushNotificationContent(
            "Bảo vệ tạm tắt",
            "Tính năng bảo vệ trên máy tính đang tạm tắt. Mở ứng dụng để kiểm tra."),
        PushNotificationType.SecurityAlert => new PushNotificationContent(
            "Cảnh báo bảo mật",
            "Có cảnh báo bảo mật mới. Mở ứng dụng để xem chi tiết."),
        PushNotificationType.BlockedAttempt => new PushNotificationContent(
            "Truy cập bị chặn",
            "Có lượt truy cập trang web bị chặn trên máy tính. Mở ứng dụng để xem báo cáo."),
        PushNotificationType.ActivityAlert => new PushNotificationContent(
            "Hoạt động trong phiên học",
            "Phát hiện ứng dụng hoặc trang web mới trong phiên học được bảo vệ. Mở ứng dụng để xem chi tiết."),
        PushNotificationType.SessionActivityReport => new PushNotificationContent(
            "Báo cáo phiên học",
            "Báo cáo hoạt động của phiên học đã sẵn sàng. Mở ứng dụng để xem chi tiết."),
        PushNotificationType.SubscriptionUpdated => new PushNotificationContent(
            "Gói thuê bao cập nhật",
            "Trạng thái gói bản quyền gia đình vừa được cập nhật. Mở ứng dụng để kiểm tra."),
        PushNotificationType.CommandCompleted => new PushNotificationContent(
            "Lệnh từ xa hoàn tất",
            "Máy tính vừa phản hồi yêu cầu điều khiển từ xa. Mở ứng dụng để xem kết quả."),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private static PushNotificationContent CreateAttentionAlertContent(string? reason) =>
        reason?.Trim().ToLowerInvariant() switch
        {
            "frequent_yawning" => new PushNotificationContent(
                "Gợi ý nghỉ giải lao ngắn",
                "Ghi nhận dấu hiệu ngáp liên tiếp trong buổi học. Có thể gợi ý nghỉ ngơi ngắn và mở ứng dụng để xem báo cáo."),
            "drowsy_eyes" => new PushNotificationContent(
                "Dấu hiệu mỏi mắt trong buổi học",
                "Ghi nhận dấu hiệu mỏi mắt hoặc buồn ngủ trong buổi học. Có thể gợi ý nghỉ mắt 20 giây."),
            "gaze_off_screen" => new PushNotificationContent(
                "Cảnh báo tập trung ánh mắt",
                "Ghi nhận ánh mắt rời khỏi màn hình kéo dài trong buổi học. Mở ứng dụng để xem báo cáo."),
            _ => new PushNotificationContent(
                "Cảnh báo tập trung",
                "Có cảnh báo mới về mức độ tập trung trong buổi học. Mở ứng dụng để xem báo cáo."),
        };
}
