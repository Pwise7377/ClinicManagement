using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.Services.Settings;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App;

public partial class MainWindow : Window
{
    private static readonly DependencyProperty HighContrastModeProperty =
        DependencyProperty.Register("HighContrastMode", typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false, OnContrastChanged));

    private readonly ResourceDictionary _contrastPalette = new()
    {
        Source = new Uri("/ClinicManagement.App;component/Views/Layout/HighContrast.xaml", UriKind.Relative)
    };

    public MainWindow() : this(new MainViewModel()) { }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        // Keep the original window-scoped key for modules using the first shell palette.
        Resources["Shell.Font"] = FindResource("Clinic.Font.Family");
        DataContext = viewModel;
        SetResourceReference(HighContrastModeProperty, SystemParameters.HighContrastKey);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ApplyResponsiveSidebar(e.NewSize.Width);
        }
    }

    public void ApplyPreferences(JsonUserSettingsService settingsService, UserPreferences preferences)
    {
        settingsService.ApplyThemeResources(Application.Current?.Resources, Resources, preferences);
        if (DataContext is MainViewModel viewModel)
        {
            var effectiveWidth = ActualWidth > 0 ? ActualWidth : Width;
            viewModel.ApplyUiPreferences(preferences, effectiveWidth);
        }
    }

    private static void OnContrastChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var window = (MainWindow)sender;
        if ((bool)args.NewValue)
        {
            window.Resources.MergedDictionaries.Add(window._contrastPalette);
        }
        else
        {
            window.Resources.MergedDictionaries.Remove(window._contrastPalette);
        }
    }

    private void Minimize(object sender, ExecutedRoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximize(object sender, ExecutedRoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void CloseWindow(object sender, ExecutedRoutedEventArgs e) => SystemCommands.CloseWindow(this);
}
