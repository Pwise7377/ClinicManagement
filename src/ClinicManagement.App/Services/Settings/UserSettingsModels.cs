namespace ClinicManagement.App.Services.Settings;

public static class ThemeModes
{
    public const string Light = "Light";
    public const string Dark = "Dark";
}

public static class AccentPresetKeys
{
    public const string MedClinicBlue = "MedClinicBlue";
    public const string EmeraldTeal = "EmeraldTeal";
    public const string IndigoRoyal = "IndigoRoyal";
}

public static class SidebarBehaviorModes
{
    public const string Auto = "Auto";
    public const string Expanded = "Expanded";
    public const string Collapsed = "Collapsed";
}

public static class PaperSizeOptions
{
    public const string A4 = "A4";
    public const string A5 = "A5";
}

public sealed record AccentPaletteOption(
    string Key,
    string Label,
    string Description,
    string ActiveHex,
    string BrandHex,
    string BarHex,
    string PanelHex);

public sealed record UserPreferences(
    string AccentPresetKey = AccentPresetKeys.MedClinicBlue,
    int UiScalePercent = 100,
    string SidebarMode = SidebarBehaviorModes.Auto,
    bool ShowShortcutHints = true,
    string ClinicName = "PHÒNG KHÁM ĐA KHOA NGOẠI TRÚ MEDCLINIC",
    string ClinicAddress = "Khu phố 6, P. Linh Trung, TP. Thủ Đức, TP.HCM",
    string ClinicPhone = "1900 6868",
    string ClinicFooterNote = "Cảm ơn quý khách đã tin tưởng và sử dụng dịch vụ tại MedClinic!",
    string DefaultPaperSize = PaperSizeOptions.A4,
    string ThemeMode = ThemeModes.Light)
{
    public static UserPreferences Default { get; } = new();

    public bool IsDarkMode => string.Equals(ThemeMode, ThemeModes.Dark, StringComparison.OrdinalIgnoreCase);

    public UserPreferences Normalize()
    {
        var accent = AccentPresetKey is AccentPresetKeys.EmeraldTeal or AccentPresetKeys.IndigoRoyal
            ? AccentPresetKey
            : AccentPresetKeys.MedClinicBlue;

        var themeMode = string.Equals(ThemeMode, ThemeModes.Dark, StringComparison.OrdinalIgnoreCase)
            ? ThemeModes.Dark
            : ThemeModes.Light;

        var scale = UiScalePercent switch
        {
            <= 95 => 95,
            >= 110 => 110,
            _ => 100
        };

        var sidebar = SidebarMode is SidebarBehaviorModes.Expanded or SidebarBehaviorModes.Collapsed
            ? SidebarMode
            : SidebarBehaviorModes.Auto;

        var paper = string.Equals(DefaultPaperSize, PaperSizeOptions.A5, StringComparison.OrdinalIgnoreCase)
            ? PaperSizeOptions.A5
            : PaperSizeOptions.A4;

        return new UserPreferences(
            AccentPresetKey: accent,
            UiScalePercent: scale,
            SidebarMode: sidebar,
            ShowShortcutHints: ShowShortcutHints,
            ClinicName: string.IsNullOrWhiteSpace(ClinicName) ? Default.ClinicName : ClinicName.Trim(),
            ClinicAddress: string.IsNullOrWhiteSpace(ClinicAddress) ? Default.ClinicAddress : ClinicAddress.Trim(),
            ClinicPhone: string.IsNullOrWhiteSpace(ClinicPhone) ? Default.ClinicPhone : ClinicPhone.Trim(),
            ClinicFooterNote: string.IsNullOrWhiteSpace(ClinicFooterNote) ? Default.ClinicFooterNote : ClinicFooterNote.Trim(),
            DefaultPaperSize: paper,
            ThemeMode: themeMode);
    }
}

/// <summary>
/// Live snapshot of clinic branding and default print page width shared with WPF FlowDocument print builders (NFR-08).
/// </summary>
public static class ClinicPrintProfile
{
    private static readonly object SyncRoot = new();
    private static UserPreferences _current = UserPreferences.Default;

    public static string ClinicName
    {
        get { lock (SyncRoot) return _current.ClinicName; }
    }

    public static string ClinicAddress
    {
        get { lock (SyncRoot) return _current.ClinicAddress; }
    }

    public static string ClinicPhone
    {
        get { lock (SyncRoot) return _current.ClinicPhone; }
    }

    public static string ClinicFooterNote
    {
        get { lock (SyncRoot) return _current.ClinicFooterNote; }
    }

    public static string DefaultPaperSize
    {
        get { lock (SyncRoot) return _current.DefaultPaperSize; }
    }

    /// <summary>
    /// Page width in WPF DIPs (96 DPI): A4 = 793.7, A5 = 559.4.
    /// </summary>
    public static double DefaultPageWidth
    {
        get
        {
            lock (SyncRoot)
            {
                return string.Equals(_current.DefaultPaperSize, PaperSizeOptions.A5, StringComparison.OrdinalIgnoreCase)
                    ? 559.4
                    : 793.7;
            }
        }
    }

    public static string HeaderAddressLine
    {
        get
        {
            lock (SyncRoot)
            {
                return $"Địa chỉ: {_current.ClinicAddress}  •  Hotline: {_current.ClinicPhone}";
            }
        }
    }

    public static void Update(UserPreferences preferences)
    {
        var normalized = (preferences ?? UserPreferences.Default).Normalize();
        lock (SyncRoot)
        {
            _current = normalized;
        }
    }
}
