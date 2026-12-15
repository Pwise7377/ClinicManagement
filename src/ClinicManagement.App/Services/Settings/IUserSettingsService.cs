namespace ClinicManagement.App.Services.Settings;

public interface IUserSettingsService
{
    UserPreferences Current { get; }
    string SettingsFilePath { get; }
    event EventHandler<UserPreferences>? SettingsChanged;

    IReadOnlyList<AccentPaletteOption> GetAccentPresets();
    AccentPaletteOption ResolveAccent(string? presetKey);
    UserPreferences Save(UserPreferences preferences);
    UserPreferences ResetToDefaults();
}
