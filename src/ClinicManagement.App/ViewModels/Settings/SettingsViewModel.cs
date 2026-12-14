using ClinicManagement.App.Services.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Settings;

public sealed record AccentPresetItem(
    string Key,
    string Label,
    string Description,
    string ActiveHex,
    string BarHex,
    bool IsSelected);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IUserSettingsService _settingsService;
    private readonly Action? _onChangePassword;
    private readonly Action? _onLogout;
    private readonly Func<string, string, bool>? _confirmAction;

    public SettingsViewModel(
        IUserSettingsService settingsService,
        ShellRole role,
        string displayName,
        string username,
        IReadOnlyList<string> moduleTitles,
        Action? onChangePassword = null,
        Action? onLogout = null,
        Func<string, string, bool>? confirmAction = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        Role = role;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Người dùng MedClinic" : displayName;
        UsernameDisplay = string.IsNullOrWhiteSpace(username) ? "Chế độ xem thử UI" : $"@{username}";
        AuthorizedModules = moduleTitles ?? [];
        _onChangePassword = onChangePassword;
        _onLogout = onLogout;
        _confirmAction = confirmAction;

        var words = DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        AvatarInitials = (words.Length switch
        {
            0 => "MC",
            1 => words[0][0].ToString(),
            _ => $"{words[0][0]}{words[^1][0]}"
        }).ToUpperInvariant();

        LoadFromPreferences(_settingsService.Current);
        _settingsService.SettingsChanged += (_, prefs) =>
        {
            if (!string.Equals(ThemeMode, prefs.ThemeMode, StringComparison.OrdinalIgnoreCase))
            {
                ThemeMode = prefs.ThemeMode;
            }
        };
    }

    public ShellRole Role { get; }
    public string DisplayName { get; }
    public string UsernameDisplay { get; }
    public string AvatarInitials { get; }
    public IReadOnlyList<string> AuthorizedModules { get; }
    public string SettingsFilePath => _settingsService.SettingsFilePath;

    public bool CanEditClinicPrintSettings => Role == ShellRole.Admin;
    public bool CanChangePassword => _onChangePassword is not null;
    public bool CanLogout => _onLogout is not null;

    public string RoleDisplayName => Role switch
    {
        ShellRole.Admin => "Quản trị viên",
        ShellRole.Doctor => "Bác sĩ",
        _ => "Lễ tân"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAppearanceSection))]
    [NotifyPropertyChangedFor(nameof(IsAccountSection))]
    [NotifyPropertyChangedFor(nameof(IsClinicPrintSection))]
    private int _selectedSectionIndex;

    public bool IsAppearanceSection => SelectedSectionIndex == 0;
    public bool IsAccountSection => SelectedSectionIndex == 1;
    public bool IsClinicPrintSection => SelectedSectionIndex == 2 && CanEditClinicPrintSettings;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLightMode))]
    [NotifyPropertyChangedFor(nameof(IsDarkMode))]
    private string _themeMode = ThemeModes.Light;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccentOptions))]
    private string _selectedAccentKey = AccentPresetKeys.MedClinicBlue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScale95))]
    [NotifyPropertyChangedFor(nameof(IsScale100))]
    [NotifyPropertyChangedFor(nameof(IsScale110))]
    private int _uiScalePercent = 100;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSidebarAuto))]
    [NotifyPropertyChangedFor(nameof(IsSidebarExpanded))]
    [NotifyPropertyChangedFor(nameof(IsSidebarCollapsed))]
    private string _sidebarMode = SidebarBehaviorModes.Auto;

    [ObservableProperty]
    private bool _showShortcutHints = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrintPreviewHeaderAddress))]
    private string _clinicName = UserPreferences.Default.ClinicName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrintPreviewHeaderAddress))]
    private string _clinicAddress = UserPreferences.Default.ClinicAddress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrintPreviewHeaderAddress))]
    private string _clinicPhone = UserPreferences.Default.ClinicPhone;

    [ObservableProperty]
    private string _clinicFooterNote = UserPreferences.Default.ClinicFooterNote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPaperA4))]
    [NotifyPropertyChangedFor(nameof(IsPaperA5))]
    [NotifyPropertyChangedFor(nameof(PaperSizeDescription))]
    private string _defaultPaperSize = PaperSizeOptions.A4;

    public bool IsLightMode => !string.Equals(ThemeMode, ThemeModes.Dark, StringComparison.OrdinalIgnoreCase);
    public bool IsDarkMode => string.Equals(ThemeMode, ThemeModes.Dark, StringComparison.OrdinalIgnoreCase);

    public bool IsScale95 => UiScalePercent == 95;
    public bool IsScale100 => UiScalePercent == 100;
    public bool IsScale110 => UiScalePercent == 110;

    public bool IsSidebarAuto => string.Equals(SidebarMode, SidebarBehaviorModes.Auto, StringComparison.Ordinal);
    public bool IsSidebarExpanded => string.Equals(SidebarMode, SidebarBehaviorModes.Expanded, StringComparison.Ordinal);
    public bool IsSidebarCollapsed => string.Equals(SidebarMode, SidebarBehaviorModes.Collapsed, StringComparison.Ordinal);

    public bool IsPaperA4 => string.Equals(DefaultPaperSize, PaperSizeOptions.A4, StringComparison.OrdinalIgnoreCase);
    public bool IsPaperA5 => string.Equals(DefaultPaperSize, PaperSizeOptions.A5, StringComparison.OrdinalIgnoreCase);
    public string PaperSizeDescription => IsPaperA5 ? "Khổ A5 (148 × 210 mm — gọn cho đơn thuốc / hóa đơn)" : "Khổ A4 (210 × 297 mm — chuẩn báo cáo & hóa đơn)";
    public string PrintPreviewHeaderAddress => $"Địa chỉ: {ClinicAddress}  •  Hotline: {ClinicPhone}";

    public IReadOnlyList<AccentPresetItem> AccentOptions =>
        _settingsService.GetAccentPresets()
            .Select(p => new AccentPresetItem(
                p.Key,
                p.Label,
                p.Description,
                p.ActiveHex,
                p.BarHex,
                string.Equals(p.Key, SelectedAccentKey, StringComparison.Ordinal)))
            .ToList();

    [RelayCommand]
    private void SelectSection(string? indexText)
    {
        if (!int.TryParse(indexText, out var index))
        {
            return;
        }

        if (index == 2 && !CanEditClinicPrintSettings)
        {
            return;
        }

        SelectedSectionIndex = Math.Clamp(index, 0, CanEditClinicPrintSettings ? 2 : 1);
    }

    [RelayCommand]
    private void SelectThemeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return;
        }

        ThemeMode = string.Equals(mode, ThemeModes.Dark, StringComparison.OrdinalIgnoreCase)
            ? ThemeModes.Dark
            : ThemeModes.Light;
        SaveCurrentPreferences(IsDarkMode
            ? "Đã chuyển sang chế độ Tối (Dark Mode) cho toàn bộ ứng dụng."
            : "Đã chuyển sang chế độ Sáng (Light Mode) cho toàn bộ ứng dụng.");
    }

    [RelayCommand]
    private void SelectAccent(string? presetKey)
    {
        if (string.IsNullOrWhiteSpace(presetKey))
        {
            return;
        }

        SelectedAccentKey = presetKey;
        SaveCurrentPreferences("Đã áp dụng tông màu nhấn mới cho toàn bộ ứng dụng.");
    }

    [RelayCommand]
    private void SelectUiScale(string? scaleText)
    {
        if (!int.TryParse(scaleText, out var scale))
        {
            return;
        }

        UiScalePercent = scale;
        SaveCurrentPreferences($"Đã cập nhật tỷ lệ hiển thị giao diện sang {UiScalePercent}%.");
    }

    [RelayCommand]
    private void SelectSidebarMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return;
        }

        SidebarMode = mode;
        var label = mode switch
        {
            SidebarBehaviorModes.Expanded => "Luôn mở rộng",
            SidebarBehaviorModes.Collapsed => "Luôn thu gọn",
            _ => "Tự động theo kích thước cửa sổ"
        };
        SaveCurrentPreferences($"Đã chuyển thanh điều hướng sang chế độ: {label}.");
    }

    [RelayCommand]
    private void SelectPaperSize(string? paperSize)
    {
        if (!CanEditClinicPrintSettings || string.IsNullOrWhiteSpace(paperSize))
        {
            return;
        }

        DefaultPaperSize = paperSize;
        SaveCurrentPreferences($"Đã chọn khổ giấy in mặc định: {DefaultPaperSize}.");
    }

    [RelayCommand]
    private void SaveAll()
    {
        if (CanEditClinicPrintSettings && string.IsNullOrWhiteSpace(ClinicName))
        {
            SetStatus("Tên phòng khám hiển thị trên mẫu in không được để trống.", isError: true);
            return;
        }

        SaveCurrentPreferences("Đã lưu toàn bộ cài đặt giao diện & hệ thống.");
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        if (_confirmAction is not null &&
            !_confirmAction(
                "Khôi phục cài đặt mặc định",
                "Đặt lại màu nhấn, tỷ lệ hiển thị, hành vi thanh điều hướng và thông tin mẫu in về mặc định của MedClinic?"))
        {
            return;
        }

        var reset = _settingsService.ResetToDefaults();
        LoadFromPreferences(reset);
        SetStatus("Đã khôi phục toàn bộ cài đặt về mặc định.", isError: false);
    }

    [RelayCommand(CanExecute = nameof(CanChangePassword))]
    private void OpenChangePassword() => _onChangePassword?.Invoke();

    [RelayCommand(CanExecute = nameof(CanLogout))]
    private void ExecuteLogout() => _onLogout?.Invoke();

    partial void OnShowShortcutHintsChanged(bool value)
    {
        // Avoid writing during initial hydration by checking against persisted value.
        if (_settingsService.Current.ShowShortcutHints != value)
        {
            SaveCurrentPreferences(value
                ? "Đã bật hiển thị gợi ý phím tắt nhanh."
                : "Đã tắt gợi ý phím tắt nhanh.");
        }
    }

    private void LoadFromPreferences(UserPreferences prefs)
    {
        ThemeMode = prefs.ThemeMode;
        SelectedAccentKey = prefs.AccentPresetKey;
        UiScalePercent = prefs.UiScalePercent;
        SidebarMode = prefs.SidebarMode;
        ShowShortcutHints = prefs.ShowShortcutHints;
        ClinicName = prefs.ClinicName;
        ClinicAddress = prefs.ClinicAddress;
        ClinicPhone = prefs.ClinicPhone;
        ClinicFooterNote = prefs.ClinicFooterNote;
        DefaultPaperSize = prefs.DefaultPaperSize;
    }

    private void SaveCurrentPreferences(string successMessage)
    {
        var current = _settingsService.Current;
        var updated = new UserPreferences(
            AccentPresetKey: SelectedAccentKey,
            UiScalePercent: UiScalePercent,
            SidebarMode: SidebarMode,
            ShowShortcutHints: ShowShortcutHints,
            ClinicName: CanEditClinicPrintSettings ? ClinicName : current.ClinicName,
            ClinicAddress: CanEditClinicPrintSettings ? ClinicAddress : current.ClinicAddress,
            ClinicPhone: CanEditClinicPrintSettings ? ClinicPhone : current.ClinicPhone,
            ClinicFooterNote: CanEditClinicPrintSettings ? ClinicFooterNote : current.ClinicFooterNote,
            DefaultPaperSize: CanEditClinicPrintSettings ? DefaultPaperSize : current.DefaultPaperSize,
            ThemeMode: ThemeMode);

        var saved = _settingsService.Save(updated);
        LoadFromPreferences(saved);
        SetStatus(successMessage, isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        IsError = isError;
        StatusMessage = message;
    }
}
