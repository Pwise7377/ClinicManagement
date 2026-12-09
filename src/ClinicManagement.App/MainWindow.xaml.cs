using System.Windows;
using System.Windows.Input;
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

    public MainWindow() : this(CreateStartupViewModel()) { }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        // Keep the original window-scoped key for modules using the first shell palette.
        Resources["Shell.Font"] = FindResource("Clinic.Font.Family");
        DataContext = viewModel;
        SetResourceReference(HighContrastModeProperty, SystemParameters.HighContrastKey);
    }

    private static MainViewModel CreateStartupViewModel()
    {
#if DEBUG
        foreach (var argument in Environment.GetCommandLineArgs().Skip(1))
        {
            ShellRole? role = argument switch
            {
                "--preview=Admin" => ShellRole.Admin,
                "--preview=Doctor" => ShellRole.Doctor,
                "--preview=Receptionist" => ShellRole.Receptionist,
                _ => null
            };
            if (role.HasValue)
            {
                return new MainViewModel(role, "Tài khoản xem thử");
            }
        }
#endif
        return new MainViewModel();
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
