using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Notifications;

public sealed class JsonNotificationService : INotificationService
{
    private const int MaxStoredItems = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _sync = new();
    private readonly string _filePath;
    private List<ClinicNotification> _items;

    public JsonNotificationService(string? customFilePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(customFilePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MedClinic",
                "notifications.json")
            : customFilePath;

        _items = LoadOrSeed();
    }

    public string StorageFilePath => _filePath;
    public event EventHandler? NotificationsChanged;

    public IReadOnlyList<ClinicNotification> GetNotifications(ShellRole role, int? doctorId = null)
    {
        lock (_sync)
        {
            return _items
                .Where(n => MatchesRecipient(n, role, doctorId))
                .OrderByDescending(n => n.CreatedAt)
                .ToList();
        }
    }

    public int GetUnreadCount(ShellRole role, int? doctorId = null)
    {
        lock (_sync)
        {
            return _items.Count(n => !n.IsRead && MatchesRecipient(n, role, doctorId));
        }
    }

    public ClinicNotification Publish(PublishNotificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var created = new ClinicNotification(
            Id: Guid.NewGuid().ToString("N")[..12],
            TargetRole: request.TargetRole,
            TargetDoctorId: request.TargetDoctorId,
            Category: string.IsNullOrWhiteSpace(request.Category) ? NotificationCategories.System : request.Category,
            Severity: string.IsNullOrWhiteSpace(request.Severity) ? NotificationSeverities.Info : request.Severity,
            Title: request.Title?.Trim() ?? "Thông báo mới",
            Message: request.Message?.Trim() ?? string.Empty,
            TargetModuleId: request.TargetModuleId?.Trim() ?? string.Empty,
            ActorName: string.IsNullOrWhiteSpace(request.ActorName) ? "Hệ thống" : request.ActorName.Trim(),
            CreatedAt: DateTime.Now,
            IsRead: false);

        lock (_sync)
        {
            _items.Insert(0, created);
            if (_items.Count > MaxStoredItems)
            {
                _items = _items.Take(MaxStoredItems).ToList();
            }

            PersistToDiskLocked();
        }

        NotificationsChanged?.Invoke(this, EventArgs.Empty);
        return created;
    }

    public void MarkAsRead(string notificationId)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
        {
            return;
        }

        var changed = false;
        lock (_sync)
        {
            var idx = _items.FindIndex(n => string.Equals(n.Id, notificationId, StringComparison.Ordinal));
            if (idx >= 0 && !_items[idx].IsRead)
            {
                _items[idx] = _items[idx] with { IsRead = true };
                PersistToDiskLocked();
                changed = true;
            }
        }

        if (changed)
        {
            NotificationsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void MarkAllAsRead(ShellRole role, int? doctorId = null)
    {
        var changed = false;
        lock (_sync)
        {
            for (var i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsRead && MatchesRecipient(_items[i], role, doctorId))
                {
                    _items[i] = _items[i] with { IsRead = true };
                    changed = true;
                }
            }

            if (changed)
            {
                PersistToDiskLocked();
            }
        }

        if (changed)
        {
            NotificationsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ClearRead(ShellRole role, int? doctorId = null)
    {
        var removed = 0;
        lock (_sync)
        {
            removed = _items.RemoveAll(n => n.IsRead && MatchesRecipient(n, role, doctorId));
            if (removed > 0)
            {
                PersistToDiskLocked();
            }
        }

        if (removed > 0)
        {
            NotificationsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool MatchesRecipient(ClinicNotification n, ShellRole role, int? doctorId)
    {
        if (n.TargetRole != role)
        {
            return false;
        }

        if (role != ShellRole.Doctor || !n.TargetDoctorId.HasValue || !doctorId.HasValue)
        {
            return true;
        }

        return n.TargetDoctorId.Value == doctorId.Value;
    }

    private List<ClinicNotification> LoadOrSeed()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var parsed = JsonSerializer.Deserialize<List<ClinicNotification>>(json, JsonOptions);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back to fresh seed if JSON is unreadable.
        }

        var seeded = CreateInitialSeedNotifications();
        lock (_sync)
        {
            _items = seeded;
            PersistToDiskLocked();
        }

        return seeded;
    }

    private void PersistToDiskLocked()
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(_items, JsonOptions);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Keep notifications working in-memory even if local disk is read-only.
        }
    }

    private static List<ClinicNotification> CreateInitialSeedNotifications()
    {
        var now = DateTime.Now;
        var dateStamp = now.ToString("yyyyMMdd");

        return
        [
            // Admin notifications
            new(
                Id: "seed-adm-01",
                TargetRole: ShellRole.Admin,
                TargetDoctorId: null,
                Category: NotificationCategories.Discount,
                Severity: NotificationSeverities.Warning,
                Title: "Đề xuất giảm giá thủ công mới",
                Message: $"Lễ tân Trần Thị Bình đề xuất giảm 80.000 đ cho hóa đơn HD-{dateStamp}-001 (Nguyễn Minh Quân).",
                TargetModuleId: "discounts",
                ActorName: "Lễ tân Trần Thị Bình",
                CreatedAt: now.AddMinutes(-18),
                IsRead: false),
            new(
                Id: "seed-adm-02",
                TargetRole: ShellRole.Admin,
                TargetDoctorId: null,
                Category: NotificationCategories.Schedule,
                Severity: NotificationSeverities.Info,
                Title: "4 đăng ký lịch rảnh chờ duyệt",
                Message: "BS. Nguyễn Văn An và các bác sĩ vừa gửi đăng ký lịch rảnh cho tuần tới.",
                TargetModuleId: "shifts",
                ActorName: "BS. Nguyễn Văn An",
                CreatedAt: now.AddHours(-1),
                IsRead: false),
            new(
                Id: "seed-adm-03",
                TargetRole: ShellRole.Admin,
                TargetDoctorId: null,
                Category: NotificationCategories.Schedule,
                Severity: NotificationSeverities.Danger,
                Title: "Yêu cầu đổi / hủy ca trực",
                Message: "Có 2 yêu cầu đổi/hủy ca trực từ bác sĩ cần kiểm tra lịch hẹn bệnh nhân (SCH-07).",
                TargetModuleId: "shifts",
                ActorName: "BS. Lê Thị Mai",
                CreatedAt: now.AddHours(-3),
                IsRead: false),

            // Doctor notifications
            new(
                Id: "seed-doc-01",
                TargetRole: ShellRole.Doctor,
                TargetDoctorId: 1,
                Category: NotificationCategories.Schedule,
                Severity: NotificationSeverities.Success,
                Title: "Lịch trực tháng đã được phê duyệt",
                Message: "Quản trị viên đã duyệt lịch làm việc chính thức tháng này. Bạn có thể xuất ra Google Calendar (.ics).",
                TargetModuleId: "my-shifts",
                ActorName: "Quản trị viên hệ thống",
                CreatedAt: now.AddMinutes(-45),
                IsRead: false),
            new(
                Id: "seed-doc-02",
                TargetRole: ShellRole.Doctor,
                TargetDoctorId: 1,
                Category: NotificationCategories.Schedule,
                Severity: NotificationSeverities.Info,
                Title: "Nhắc đăng ký lịch rảnh tuần kế tiếp",
                Message: "Vui lòng cập nhật khung giờ rảnh để Quản trị viên phân bổ ca khám sớm.",
                TargetModuleId: "availability",
                ActorName: "Hệ thống MedClinic",
                CreatedAt: now.AddHours(-4),
                IsRead: false),

            // Receptionist notifications
            new(
                Id: "seed-rec-01",
                TargetRole: ShellRole.Receptionist,
                TargetDoctorId: null,
                Category: NotificationCategories.Discount,
                Severity: NotificationSeverities.Success,
                Title: "Admin đã duyệt đề xuất giảm giá",
                Message: "Đề xuất giảm 100.000 đ cho BN Trần Thị Thu Hà đã được duyệt — sẵn sàng thu tiền hóa đơn.",
                TargetModuleId: "invoices",
                ActorName: "Quản trị viên hệ thống",
                CreatedAt: now.AddMinutes(-32),
                IsRead: false),
            new(
                Id: "seed-rec-02",
                TargetRole: ShellRole.Receptionist,
                TargetDoctorId: null,
                Category: NotificationCategories.Schedule,
                Severity: NotificationSeverities.Info,
                Title: "Cập nhật lịch làm việc bác sĩ tuần này",
                Message: "Lịch trực 6 bác sĩ đã được đồng bộ, sẵn sàng tra cứu khi đặt lịch hẹn.",
                TargetModuleId: "doctor-schedule",
                ActorName: "Quản trị viên hệ thống",
                CreatedAt: now.AddHours(-2),
                IsRead: false)
        ];
    }
}
