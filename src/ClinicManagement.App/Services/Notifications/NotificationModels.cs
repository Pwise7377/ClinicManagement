using System.Text.Json.Serialization;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Notifications;

public static class NotificationSeverities
{
    public const string Info = "Info";
    public const string Success = "Success";
    public const string Warning = "Warning";
    public const string Danger = "Danger";
}

public static class NotificationCategories
{
    public const string Discount = "Giảm giá";
    public const string Schedule = "Lịch làm việc";
    public const string Billing = "Hóa đơn";
    public const string System = "Hệ thống";
}

public sealed record PublishNotificationRequest(
    ShellRole TargetRole,
    string Category,
    string Severity,
    string Title,
    string Message,
    string TargetModuleId,
    string ActorName = "Hệ thống",
    int? TargetDoctorId = null);

public sealed record ClinicNotification(
    string Id,
    ShellRole TargetRole,
    int? TargetDoctorId,
    string Category,
    string Severity,
    string Title,
    string Message,
    string TargetModuleId,
    string ActorName,
    DateTime CreatedAt,
    bool IsRead)
{
    [JsonIgnore]
    public bool IsUnread => !IsRead;

    [JsonIgnore]
    public string RelativeTimeDisplay
    {
        get
        {
            var delta = DateTime.Now - CreatedAt;
            if (delta.TotalSeconds < 60)
            {
                return "Vừa xong";
            }

            if (delta.TotalMinutes < 60)
            {
                return $"{(int)delta.TotalMinutes} phút trước";
            }

            if (delta.TotalHours < 24 && CreatedAt.Date == DateTime.Today)
            {
                return $"{(int)delta.TotalHours} giờ trước";
            }

            if (CreatedAt.Date == DateTime.Today.AddDays(-1))
            {
                return $"Hôm qua {CreatedAt:HH:mm}";
            }

            return CreatedAt.ToString("dd/MM HH:mm");
        }
    }

    [JsonIgnore]
    public string TargetModuleLabel => TargetModuleId switch
    {
        "discounts" => "Mở Duyệt giảm giá →",
        "shifts" => "Mở Xếp ca làm việc →",
        "invoices" => "Mở Hóa đơn & Thanh toán →",
        "my-shifts" => "Mở Lịch làm việc của tôi →",
        "availability" => "Mở Đăng ký lịch rảnh →",
        "doctor-schedule" => "Mở Lịch làm việc bác sĩ →",
        _ => "Xem chi tiết →"
    };

    [JsonIgnore]
    public string AccentHex => Severity switch
    {
        NotificationSeverities.Success => "#059669",
        NotificationSeverities.Warning => "#D97706",
        NotificationSeverities.Danger => "#DC2626",
        _ => "#1971C2"
    };

    [JsonIgnore]
    public string BadgeBackgroundHex => Severity switch
    {
        NotificationSeverities.Success => "#DCFCE7",
        NotificationSeverities.Warning => "#FEF3C7",
        NotificationSeverities.Danger => "#FEE2E2",
        _ => "#DBEAFE"
    };

    [JsonIgnore]
    public string BadgeForegroundHex => Severity switch
    {
        NotificationSeverities.Success => "#065F46",
        NotificationSeverities.Warning => "#92400E",
        NotificationSeverities.Danger => "#991B1B",
        _ => "#1E40AF"
    };
}
