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
    /// Updates DynamicResource semantic theme, base control, and shell brushes on Application and Window levels
    /// so Light/Dark mode and Accent preset changes take effect immediately without restart.
    /// </summary>
    public void ApplyThemeResources(ResourceDictionary? appResources, ResourceDictionary? windowResources, UserPreferences preferences)
    {
        var normalized = (preferences ?? UserPreferences.Default).Normalize();
        var isDark = normalized.IsDarkMode;
        var palette = ResolveAccent(normalized.AccentPresetKey);

        // Resolve accent colors tuned for Light or Dark contrast
        var (activeHex, brandHex, barHex, panelHex, accentSoftBgHex, accentSoftBorderHex) = isDark
            ? palette.Key switch
            {
                AccentPresetKeys.EmeraldTeal => ("#14B8A6", "#2DD4BF", "#102A2A", "#132F2E", "#133534", "#115E59"),
                AccentPresetKeys.IndigoRoyal => ("#6366F1", "#818CF8", "#1B1F3B", "#1F2442", "#24294D", "#4338CA"),
                _ => ("#3B82F6", "#60A5FA", "#13233A", "#17253B", "#1A2E4C", "#2563EB")
            }
            : (palette.ActiveHex, palette.BrandHex, palette.BarHex, palette.PanelHex, "#EFF6FF", "#BFDBFE");

        var activeColor = ParseColor(activeHex);
        var brandColor = ParseColor(brandHex);
        var barColor = ParseColor(barHex);
        var panelColor = ParseColor(panelHex);

        // Core Light/Dark palette
        var canvasHex = isDark ? "#0F172A" : "#F8F9FF";
        var surfaceHex = isDark ? "#1E293B" : "#FFFFFF";
        var surfaceSubtleHex = isDark ? "#162032" : "#F8FAFC";
        var surfaceMutedHex = isDark ? "#243247" : "#F1F5F9";
        var borderHex = isDark ? "#334155" : "#CBD5E1";
        var borderSubtleHex = isDark ? "#293548" : "#E2E8F0";
        var borderStrongHex = isDark ? "#475569" : "#94A3B8";
        var textPrimaryHex = isDark ? "#F1F5F9" : "#0B1C30";
        var textBodyHex = isDark ? "#CBD5E1" : "#334155";
        var textSecondaryHex = isDark ? "#94A3B8" : "#475569";
        var textMutedHex = isDark ? "#94A3B8" : "#64748B";
        var actionHex = isDark ? "#283548" : "#F1F5F9";
        var hoverHex = isDark ? "#334155" : "#E2E8F0";
        var dangerHex = isDark ? "#DC2626" : "#BA1A1A";

        var shellDividerHex = isDark ? "#334155" : "#C1C7D3";
        var shellAvatarHex = isDark ? "#1E3A5F" : "#D3E3FF";
        var shellBadgeHex = isDark ? "#134E3A" : "#79F6C2";
        var shellBadgeInkHex = isDark ? "#6EE7B7" : "#007150";
        var shellTextHex = isDark ? "#CBD5E1" : "#414751";

        if (appResources is not null)
        {
            // Base Clinic.* control tokens (keep Clinic.Color.Action neutral so secondary buttons stay subtle)
            SetColorAndBrush(appResources, "Clinic.Color.Surface", "Clinic.Brush.Surface", surfaceHex);
            SetColorAndBrush(appResources, "Clinic.Color.Text", "Clinic.Brush.Text", textPrimaryHex);
            SetColorAndBrush(appResources, "Clinic.Color.Border", "Clinic.Brush.Border", borderHex);
            SetColorAndBrush(appResources, "Clinic.Color.Action", "Clinic.Brush.Action", actionHex);
            SetColorAndBrush(appResources, "Clinic.Color.Hover", "Clinic.Brush.Hover", hoverHex);
            SetColorAndBrush(appResources, "Clinic.Color.Active", "Clinic.Brush.Active", activeHex);
            SetColorAndBrush(appResources, "Clinic.Color.OnActive", "Clinic.Brush.OnActive", "#FFFFFF");
            SetColorAndBrush(appResources, "Clinic.Color.Muted", "Clinic.Brush.Muted", textMutedHex);
            SetColorAndBrush(appResources, "Clinic.Color.Danger", "Clinic.Brush.Danger", dangerHex);
            SetColorAndBrush(appResources, "Clinic.Color.OnDanger", "Clinic.Brush.OnDanger", "#FFFFFF");

            // Semantic Theme.* tokens
            appResources["Theme.Canvas"] = CreateFrozenBrush(ParseColor(canvasHex));
            appResources["Theme.Surface"] = CreateFrozenBrush(ParseColor(surfaceHex));
            appResources["Theme.SurfaceSubtle"] = CreateFrozenBrush(ParseColor(surfaceSubtleHex));
            appResources["Theme.SurfaceMuted"] = CreateFrozenBrush(ParseColor(surfaceMutedHex));
            appResources["Theme.SurfaceTinted"] = CreateFrozenBrush(panelColor);
            appResources["Theme.SurfaceTintedStrong"] = CreateFrozenBrush(barColor);

            appResources["Theme.Border"] = CreateFrozenBrush(ParseColor(borderHex));
            appResources["Theme.BorderSubtle"] = CreateFrozenBrush(ParseColor(borderSubtleHex));
            appResources["Theme.BorderStrong"] = CreateFrozenBrush(ParseColor(borderStrongHex));

            appResources["Theme.TextPrimary"] = CreateFrozenBrush(ParseColor(textPrimaryHex));
            appResources["Theme.TextBody"] = CreateFrozenBrush(ParseColor(textBodyHex));
            appResources["Theme.TextSecondary"] = CreateFrozenBrush(ParseColor(textSecondaryHex));
            appResources["Theme.TextMuted"] = CreateFrozenBrush(ParseColor(textMutedHex));

            appResources["Theme.Accent"] = CreateFrozenBrush(activeColor);
            appResources["Theme.AccentText"] = CreateFrozenBrush(brandColor);
            appResources["Theme.AccentSoftBg"] = CreateFrozenBrush(ParseColor(accentSoftBgHex));
            appResources["Theme.AccentSoftBorder"] = CreateFrozenBrush(ParseColor(accentSoftBorderHex));

            appResources["Theme.InfoBg"] = CreateFrozenBrush(ParseColor(isDark ? "#1E3A5F" : "#DBEAFE"));
            appResources["Theme.InfoBorder"] = CreateFrozenBrush(ParseColor(isDark ? "#2563EB" : "#93C5FD"));
            appResources["Theme.InfoFg"] = CreateFrozenBrush(ParseColor(isDark ? "#93C5FD" : "#1E40AF"));

            appResources["Theme.SuccessBg"] = CreateFrozenBrush(ParseColor(isDark ? "#0F2E24" : "#ECFDF5"));
            appResources["Theme.SuccessBgStrong"] = CreateFrozenBrush(ParseColor(isDark ? "#134E3A" : "#D1FAE5"));
            appResources["Theme.SuccessBorder"] = CreateFrozenBrush(ParseColor(isDark ? "#15803D" : "#A7F3D0"));
            appResources["Theme.SuccessFg"] = CreateFrozenBrush(ParseColor(isDark ? "#6EE7B7" : "#065F46"));
            appResources["Theme.SuccessAccent"] = CreateFrozenBrush(ParseColor(isDark ? "#10B981" : "#006C4C"));

            appResources["Theme.WarningBg"] = CreateFrozenBrush(ParseColor(isDark ? "#3B280D" : "#FEF3C7"));
            appResources["Theme.WarningBgSoft"] = CreateFrozenBrush(ParseColor(isDark ? "#2D200C" : "#FFFBEB"));
            appResources["Theme.WarningBorder"] = CreateFrozenBrush(ParseColor(isDark ? "#B45309" : "#F59E0B"));
            appResources["Theme.WarningFg"] = CreateFrozenBrush(ParseColor(isDark ? "#FCD34D" : "#92400E"));

            appResources["Theme.DangerBg"] = CreateFrozenBrush(ParseColor(isDark ? "#3B1519" : "#FEF2F2"));
            appResources["Theme.DangerBgStrong"] = CreateFrozenBrush(ParseColor(isDark ? "#4C1D24" : "#FEE2E2"));
            appResources["Theme.DangerBorder"] = CreateFrozenBrush(ParseColor(isDark ? "#991B1B" : "#FECACA"));
            appResources["Theme.DangerFg"] = CreateFrozenBrush(ParseColor(isDark ? "#FCA5A5" : "#991B1B"));
            appResources["Theme.DangerAccent"] = CreateFrozenBrush(ParseColor(isDark ? "#EF4444" : "#BA1A1A"));

            appResources["Theme.PurpleBg"] = CreateFrozenBrush(ParseColor(isDark ? "#2E1A47" : "#F3E8FF"));
            appResources["Theme.PurpleBorder"] = CreateFrozenBrush(ParseColor(isDark ? "#7E22CE" : "#D8B4FE"));
            appResources["Theme.PurpleFg"] = CreateFrozenBrush(ParseColor(isDark ? "#D8B4FE" : "#6B21A8"));

            appResources["Theme.ChromeHover"] = CreateFrozenBrush(ParseColor(isDark ? "#22FFFFFF" : "#18000000"));
            appResources["Theme.ChromePressed"] = CreateFrozenBrush(ParseColor(isDark ? "#34FFFFFF" : "#28000000"));

            // Shell.* tokens on Application level
            ApplyShellTokens(appResources, barColor, panelColor, activeColor, brandColor,
                canvasHex, surfaceHex, textPrimaryHex, shellTextHex, shellDividerHex,
                shellAvatarHex, shellBadgeHex, shellBadgeInkHex);
        }

        if (windowResources is not null)
        {
            ApplyShellTokens(windowResources, barColor, panelColor, activeColor, brandColor,
                canvasHex, surfaceHex, textPrimaryHex, shellTextHex, shellDividerHex,
                shellAvatarHex, shellBadgeHex, shellBadgeInkHex);
        }
    }

    private static void ApplyShellTokens(
        ResourceDictionary target,
        Color barColor,
        Color panelColor,
        Color activeColor,
        Color brandColor,
        string canvasHex,
        string surfaceHex,
        string inkHex,
        string textHex,
        string dividerHex,
        string avatarHex,
        string badgeHex,
        string badgeInkHex)
    {
        target["Shell.Bar"] = CreateFrozenBrush(barColor);
        target["Shell.Canvas"] = CreateFrozenBrush(ParseColor(canvasHex));
        target["Shell.Surface"] = CreateFrozenBrush(ParseColor(surfaceHex));
        target["Shell.Panel"] = CreateFrozenBrush(panelColor);
        target["Shell.Ink"] = CreateFrozenBrush(ParseColor(inkHex));
        target["Shell.Text"] = CreateFrozenBrush(ParseColor(textHex));
        target["Shell.Active"] = CreateFrozenBrush(activeColor);
        target["Shell.Brand"] = CreateFrozenBrush(brandColor);
        target["Shell.AvatarLight"] = CreateFrozenBrush(ParseColor(avatarHex));
        target["Shell.Divider"] = CreateFrozenBrush(ParseColor(dividerHex));
        target["Shell.OnActive"] = CreateFrozenBrush(ParseColor("#FFFFFF"));
        target["Shell.Badge"] = CreateFrozenBrush(ParseColor(badgeHex));
        target["Shell.BadgeInk"] = CreateFrozenBrush(ParseColor(badgeInkHex));
    }

    private static void SetColorAndBrush(ResourceDictionary target, string colorKey, string brushKey, string hex)
    {
        var color = ParseColor(hex);
        target[colorKey] = color;
        target[brushKey] = CreateFrozenBrush(color);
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
