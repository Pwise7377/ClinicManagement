using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace ClinicManagement.App.Services.Settings;

public sealed class JsonUserSettingsService : IUserSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly IReadOnlyList<AccentPaletteOption> Presets =
    [
        new(
            AccentPresetKeys.MedClinicBlue,
            "Xanh MedClinic",
            "Màu tiêu chuẩn y tế — rõ nét, dễ đọc lâu dài",
            ActiveHex: "#1971C2",
            BrandHex: "#00589E",
            BarHex: "#DCE9FF",
            PanelHex: "#EFF4FF"),
        new(
            AccentPresetKeys.EmeraldTeal,
            "Xanh Ngọc Y Tế",
            "Tông xanh ngọc dịu mắt cho ca trực dài",
            ActiveHex: "#0F766E",
            BrandHex: "#115E59",
            BarHex: "#CCFBF1",
            PanelHex: "#F0FDFA"),
        new(
            AccentPresetKeys.IndigoRoyal,
            "Xanh Chàm Hiện Đại",
            "Tương phản cao theo phong cách quản trị hiện đại",
            ActiveHex: "#4338CA",
            BrandHex: "#3730A3",
            BarHex: "#E0E7FF",
            PanelHex: "#EEF2FF")
    ];

    private UserPreferences _current;

    public JsonUserSettingsService(string? customFilePath = null)
    {
        SettingsFilePath = string.IsNullOrWhiteSpace(customFilePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MedClinic",
                "settings.json")
            : customFilePath;

        _current = LoadFromDisk();
        ClinicPrintProfile.Update(_current);
    }

    public UserPreferences Current => _current;
    public string SettingsFilePath { get; }
    public event EventHandler<UserPreferences>? SettingsChanged;

    public IReadOnlyList<AccentPaletteOption> GetAccentPresets() => Presets;

    public AccentPaletteOption ResolveAccent(string? presetKey) =>
        Presets.FirstOrDefault(p => string.Equals(p.Key, presetKey, StringComparison.OrdinalIgnoreCase))
        ?? Presets[0];

    public UserPreferences Save(UserPreferences preferences)
    {
        var normalized = (preferences ?? UserPreferences.Default).Normalize();
        _current = normalized;
        ClinicPrintProfile.Update(normalized);
        PersistToDisk(normalized);
        SettingsChanged?.Invoke(this, normalized);
        return normalized;
    }

    public UserPreferences ResetToDefaults() => Save(UserPreferences.Default);

    /// <summary>
    /// Updates DynamicResource accent brushes on Application and Window levels so changes take effect immediately.
    /// </summary>
    public void ApplyThemeResources(ResourceDictionary? appResources, ResourceDictionary? windowResources, UserPreferences preferences)
    {
        var palette = ResolveAccent(preferences.AccentPresetKey);
        var activeColor = ParseColor(palette.ActiveHex);
        var brandColor = ParseColor(palette.BrandHex);
        var barColor = ParseColor(palette.BarHex);
        var panelColor = ParseColor(palette.PanelHex);

        if (appResources is not null)
        {
            // Only update primary accent tokens (leave Clinic.Color.Action & Clinic.Color.Hover neutral).
            appResources["Clinic.Color.Active"] = activeColor;
            appResources["Clinic.Brush.Active"] = CreateFrozenBrush(activeColor);
            appResources["Shell.Active"] = CreateFrozenBrush(activeColor);
            appResources["Shell.Brand"] = CreateFrozenBrush(brandColor);
            appResources["Shell.Bar"] = CreateFrozenBrush(barColor);
            appResources["Shell.Panel"] = CreateFrozenBrush(panelColor);
        }

        if (windowResources is not null)
        {
            windowResources["Shell.Active"] = CreateFrozenBrush(activeColor);
            windowResources["Shell.Brand"] = CreateFrozenBrush(brandColor);
            windowResources["Shell.Bar"] = CreateFrozenBrush(barColor);
            windowResources["Shell.Panel"] = CreateFrozenBrush(panelColor);
        }
    }

    private UserPreferences LoadFromDisk()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return UserPreferences.Default;
            }

            var json = File.ReadAllText(SettingsFilePath);
            var parsed = JsonSerializer.Deserialize<UserPreferences>(json, JsonOptions);
            return (parsed ?? UserPreferences.Default).Normalize();
        }
        catch
        {
            return UserPreferences.Default;
        }
    }

    private void PersistToDisk(UserPreferences preferences)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(preferences, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Keep preferences active in-memory even if local disk path is read-only.
        }
    }

    private static Color ParseColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
