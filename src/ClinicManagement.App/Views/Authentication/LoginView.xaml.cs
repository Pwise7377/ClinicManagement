using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Authentication;

namespace ClinicManagement.App.Views.Authentication;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        Preview.Source = PasswordInput;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => UsernameInput.Focus();

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        using var password = PasswordInput.SecurePassword;
        ((LoginViewModel)DataContext).UpdatePasswordPresence(password.Length > 0);
        Preview.InvalidateVisual();
    }

    private void OnEditPassword(object sender, RoutedEventArgs e) => Reveal.IsChecked = false;

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Reveal.IsChecked = false;
        PasswordInput.Clear();
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is not Window window || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            window.DragMove();
        }
    }
}
