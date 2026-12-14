using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Notifications;

public interface INotificationService
{
    event EventHandler? NotificationsChanged;

    IReadOnlyList<ClinicNotification> GetNotifications(ShellRole role, int? doctorId = null);
    int GetUnreadCount(ShellRole role, int? doctorId = null);
    ClinicNotification Publish(PublishNotificationRequest request);
    void MarkAsRead(string notificationId);
    void MarkAllAsRead(ShellRole role, int? doctorId = null);
    void ClearRead(ShellRole role, int? doctorId = null);
}
