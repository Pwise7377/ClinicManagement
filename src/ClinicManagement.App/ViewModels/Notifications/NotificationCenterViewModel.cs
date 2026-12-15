using System.Collections.ObjectModel;
using System.Windows;
using ClinicManagement.App.Services.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Notifications;

public sealed partial class NotificationCenterViewModel : ObservableObject
{
    private readonly INotificationService _notificationService;
    private readonly ShellRole _role;
    private readonly int? _doctorId;
    private readonly Action<string> _navigateToModule;
    private bool _disposed;

    public NotificationCenterViewModel(
        INotificationService notificationService,
        ShellRole role,
        int? doctorId,
        Action<string> navigateToModule)
    {
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _role = role;
        _doctorId = doctorId;
        _navigateToModule = navigateToModule ?? throw new ArgumentNullException(nameof(navigateToModule));

        VisibleNotifications = [];
        _notificationService.NotificationsChanged += OnServiceNotificationsChanged;
        Refresh();
    }

    public ObservableCollection<ClinicNotification> VisibleNotifications { get; }

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingAll))]
    private bool _showUnreadOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    [NotifyPropertyChangedFor(nameof(UnreadBadgeText))]
    [NotifyPropertyChangedFor(nameof(HeaderSummaryText))]
    [NotifyPropertyChangedFor(nameof(BellTooltip))]
    private int _unreadCount;

    [ObservableProperty]
    private int _totalCount;

    public bool IsShowingAll => !ShowUnreadOnly;
    public bool HasUnread => UnreadCount > 0;
    public string UnreadBadgeText => UnreadCount > 9 ? "9+" : UnreadCount.ToString();
    public string HeaderSummaryText => UnreadCount > 0 ? $"{UnreadCount} chưa đọc" : "Tất cả đã đọc";
    public string BellTooltip => UnreadCount > 0 ? $"Thông báo ({UnreadCount} chưa đọc)" : "Thông báo (không có tin mới)";
    public bool IsEmpty => VisibleNotifications.Count == 0;
    public string EmptyStateText => ShowUnreadOnly
        ? "Bạn đã xem hết toàn bộ thông báo mới."
        : "Chưa có thông báo nào cho phân hệ của bạn.";

    partial void OnShowUnreadOnlyChanged(bool value) => Refresh();

    [RelayCommand]
    private void TogglePopup()
    {
        if (!IsOpen)
        {
            Refresh();
        }

        IsOpen = !IsOpen;
    }

    [RelayCommand]
    private void ClosePopup() => IsOpen = false;

    [RelayCommand]
    private void ShowAll() => ShowUnreadOnly = false;

    [RelayCommand]
    private void ShowUnread() => ShowUnreadOnly = true;

    [RelayCommand]
    private void OpenNotification(ClinicNotification? notification)
    {
        if (notification is null)
        {
            return;
        }

        _notificationService.MarkAsRead(notification.Id);
        IsOpen = false;

        if (!string.IsNullOrWhiteSpace(notification.TargetModuleId))
        {
            _navigateToModule(notification.TargetModuleId);
        }
    }

    [RelayCommand]
    private void MarkAllAsRead()
    {
        _notificationService.MarkAllAsRead(_role, _doctorId);
    }

    [RelayCommand]
    private void ClearRead()
    {
        _notificationService.ClearRead(_role, _doctorId);
    }

    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        var all = _notificationService.GetNotifications(_role, _doctorId);
        TotalCount = all.Count;
        UnreadCount = all.Count(n => !n.IsRead);

        var filtered = ShowUnreadOnly ? all.Where(n => !n.IsRead) : all;
        VisibleNotifications.Clear();
        foreach (var item in filtered)
        {
            VisibleNotifications.Add(item);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyStateText));
    }

    public void Detach()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notificationService.NotificationsChanged -= OnServiceNotificationsChanged;
    }

    private void OnServiceNotificationsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Refresh();
        }
        else
        {
            _ = dispatcher.BeginInvoke(Refresh);
        }
    }
}
