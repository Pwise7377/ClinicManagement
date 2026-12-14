using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.Services.Settings;
using ClinicManagement.App.ViewModels.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Func<NavigationItem, object> _resolveContent;
    private readonly Action? _onLogout;
    private readonly Action? _onChangePassword;
    private readonly Action? _onToggleThemeMode;
    private NavigationItem? _selectedItem;
    private object? _currentViewModel;
    private bool _isSidebarCollapsed;
    private bool _hasManualSidebarOverride;
    private bool _isSettingsSelected;
    private bool _isDarkMode;
    private string _sidebarMode = SidebarBehaviorModes.Auto;
    private double _uiScaleFactor = 1.0;
    private static readonly NavigationItem SettingsNavigationItem = new("settings", "Cài đặt", "Overview");

    public MainViewModel() : this(null, string.Empty) { }

    public MainViewModel(
        ShellRole? role,
        string displayName,
        Func<NavigationItem, object>? resolveContent = null,
        Action? onLogout = null,
        Action? onChangePassword = null,
        INotificationService? notificationService = null,
        int? doctorId = null,
        Action? onToggleThemeMode = null)
    {
        Role = role;
        DisplayName = displayName;
        _onLogout = onLogout;
        _onChangePassword = onChangePassword;
        _onToggleThemeMode = onToggleThemeMode;
        LogoutCommand = new RelayCommand(ExecuteLogout, () => _onLogout is not null);
        ChangePasswordCommand = new RelayCommand(ExecuteChangePassword, () => _onChangePassword is not null);
        ToggleSidebarCommand = new RelayCommand(ToggleSidebar, () => Role.HasValue);
        OpenSettingsCommand = new RelayCommand(OpenSettings, () => Role.HasValue);
        ToggleThemeModeCommand = new RelayCommand(() => _onToggleThemeMode?.Invoke(), () => _onToggleThemeMode is not null);
        var words = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Initials = (words.Length switch
        {
            0 => string.Empty,
            1 => words[0][0].ToString(),
            _ => $"{words[0][0]}{words[^1][0]}"
        }).ToUpperInvariant();
        _resolveContent = resolveContent ?? (item => item);
        NavigationItems = role switch
        {
            ShellRole.Admin => [
                new("overview", "Tổng quan", "Overview"), new("shifts", "Xếp ca làm việc", "Shifts"),
                new("patients", "Bệnh nhân", "Patients"), new("staff", "Bác sĩ & Nhân viên", "Staff"),
                new("specialties", "Chuyên khoa", "Specialties"), new("medicines", "Thuốc & Tồn kho", "Medicines"),
                new("services", "Dịch vụ", "Services"), new("discounts", "Duyệt giảm giá", "Discounts"),
                new("income", "Báo cáo thu nhập", "Income"), new("accounts", "Tài khoản", "Accounts")],
            ShellRole.Receptionist => [
                new("appointments", "Đặt lịch hẹn", "Appointments"), new("patients", "Bệnh nhân", "ReceptionPatients"),
                new("invoices", "Hóa đơn & Thanh toán", "Invoices"), new("doctor-schedule", "Lịch làm việc bác sĩ", "Shifts")],
            ShellRole.Doctor => [
                new("examination", "Khám bệnh & Kê đơn", "Examination"), new("availability", "Đăng ký lịch rảnh", "Availability"),
                new("my-shifts", "Lịch làm việc của tôi", "MyShifts")],
            _ => []
        };
        SelectedItem = NavigationItems.FirstOrDefault();
        if (role.HasValue && notificationService is not null)
        {
            Notifications = new NotificationCenterViewModel(
                notificationService,
                role.Value,
                doctorId,
                NavigateToModuleId);
        }
    }

    public ShellRole? Role { get; }
    public string DisplayName { get; }
    public NotificationCenterViewModel? Notifications { get; }
    public bool HasNotifications => Notifications is not null;
    public IRelayCommand LogoutCommand { get; }
    public IRelayCommand ChangePasswordCommand { get; }
    public IRelayCommand ToggleSidebarCommand { get; }
    public IRelayCommand OpenSettingsCommand { get; }
    public IRelayCommand ToggleThemeModeCommand { get; }
    public bool CanToggleThemeMode => _onToggleThemeMode is not null;

    public bool IsDarkMode
    {
        get => _isDarkMode;
        private set
        {
            if (SetProperty(ref _isDarkMode, value))
            {
                OnPropertyChanged(nameof(ThemeToggleTooltip));
            }
        }
    }

    public string ThemeToggleTooltip => IsDarkMode
        ? "Chuyển sang chế độ Sáng (Light Mode)"
        : "Chuyển sang chế độ Tối (Dark Mode)";

    public bool IsSettingsSelected
    {
        get => _isSettingsSelected;
        private set => SetProperty(ref _isSettingsSelected, value);
    }

    public double UiScaleFactor
    {
        get => _uiScaleFactor;
        private set => SetProperty(ref _uiScaleFactor, value);
    }

    public bool IsSidebarCollapsed
    {
        get => _isSidebarCollapsed;
        private set
        {
            if (SetProperty(ref _isSidebarCollapsed, value))
            {
                OnPropertyChanged(nameof(SidebarWidth));
                OnPropertyChanged(nameof(SidebarToggleTooltip));
            }
        }
    }

    public double SidebarWidth => IsSidebarCollapsed ? 60.0 : 240.0;
    public string SidebarToggleTooltip => IsSidebarCollapsed
        ? "Mở rộng thanh điều hướng"
        : "Thu gọn thanh điều hướng";

    public void ApplyResponsiveSidebar(double windowWidth)
    {
        if (!Role.HasValue || _hasManualSidebarOverride || windowWidth <= 0)
        {
            return;
        }

        if (!string.Equals(_sidebarMode, SidebarBehaviorModes.Auto, StringComparison.Ordinal))
        {
            return;
        }

        IsSidebarCollapsed = windowWidth < 1180.0;
    }

    public void ApplyUiPreferences(UserPreferences preferences, double currentWindowWidth = 0)
    {
        var normalized = (preferences ?? UserPreferences.Default).Normalize();
        UiScaleFactor = normalized.UiScalePercent / 100.0;
        IsDarkMode = normalized.IsDarkMode;
        _sidebarMode = normalized.SidebarMode;
        _hasManualSidebarOverride = false;

        if (!Role.HasValue)
        {
            return;
        }

        IsSidebarCollapsed = normalized.SidebarMode switch
        {
            SidebarBehaviorModes.Expanded => false,
            SidebarBehaviorModes.Collapsed => true,
            _ => currentWindowWidth > 0 && currentWindowWidth < 1180.0
        };
    }

    public void OpenSettings()
    {
        if (!Role.HasValue)
        {
            return;
        }

        var content = _resolveContent(SettingsNavigationItem);
        SetProperty(ref _selectedItem, null, nameof(SelectedItem));
        IsSettingsSelected = true;
        CurrentViewModel = content;
        OnPropertyChanged(nameof(CurrentPageTitle));
    }

    public void NavigateToModuleId(string? moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            return;
        }

        if (string.Equals(moduleId, "settings", StringComparison.OrdinalIgnoreCase))
        {
            OpenSettings();
            return;
        }

        var target = NavigationItems.FirstOrDefault(
            nav => string.Equals(nav.Id, moduleId, StringComparison.OrdinalIgnoreCase));
        if (target is not null)
        {
            SelectedItem = target;
        }
    }

    public void DetachNotifications() => Notifications?.Detach();

    private void ToggleSidebar()
    {
        _hasManualSidebarOverride = true;
        IsSidebarCollapsed = !IsSidebarCollapsed;
    }

    private void ExecuteLogout() => _onLogout?.Invoke();
    private void ExecuteChangePassword() => _onChangePassword?.Invoke();
    private string Initials { get; }
    public string AvatarInitials => Role == ShellRole.Admin ? Initials : string.Empty;
    public string RoleName => Role switch
    {
        ShellRole.Admin => "QUẢN TRỊ VIÊN",
        ShellRole.Doctor => "BÁC SĨ",
        ShellRole.Receptionist => "Lễ tân",
        _ => string.Empty
    };
    public string RoleDisplayBadge => Role switch
    {
        ShellRole.Admin => "Quản trị viên",
        ShellRole.Doctor => "Bác sĩ",
        ShellRole.Receptionist => "Lễ tân",
        _ => string.Empty
    };
    public string SectionTitle => Role == ShellRole.Admin ? "PHÂN HỆ ADMIN" : $"PHÂN HỆ {RoleName.ToUpperInvariant()}".TrimEnd();
    public IReadOnlyList<NavigationItem> NavigationItems { get; }
    public NavigationItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (value == null || !NavigationItems.Contains(value) || (value == _selectedItem && !IsSettingsSelected))
            {
                return;
            }

            var content = _resolveContent(value);
            SetProperty(ref _selectedItem, value);
            IsSettingsSelected = false;
            CurrentViewModel = content;
            OnPropertyChanged(nameof(CurrentPageTitle));
        }
    }

    public string CurrentPageTitle => IsSettingsSelected ? "Cài đặt" : SelectedItem?.Title ?? "Chưa đăng nhập";
    public object? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }
}
