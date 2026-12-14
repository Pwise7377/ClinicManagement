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
        DataContextChanged += OnDataContextChanged;
        AttachPasswordProvider(DataContext as LoginViewModel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is LoginViewModel previousViewModel)
        {
            previousViewModel.PasswordProvider = null;
        }

        AttachPasswordProvider(e.NewValue as LoginViewModel);
    }

    private void AttachPasswordProvider(LoginViewModel? viewModel)
    {
        if (viewModel is not null)
        {
            viewModel.PasswordProvider = () => PasswordInput.SecurePassword;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateResponsiveLayout(ActualWidth);
        UsernameInput.Focus();
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var showHero = width >= 720.0;
        HeroColumn.Width = showHero ? new GridLength(0.45, GridUnitType.Star) : new GridLength(0);
        HeroPanel.Visibility = showHero ? Visibility.Visible : Visibility.Collapsed;
        CompactBrandHeader.Visibility = showHero ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        using var password = PasswordInput.SecurePassword;
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.UpdatePasswordPresence(password.Length > 0);
        }

        Preview.InvalidateVisual();
    }

    private void OnRevealToggled(object sender, RoutedEventArgs e)
    {
        Preview.InvalidateVisual();
    }

    private void OnEditPassword(object sender, RoutedEventArgs e) => Reveal.IsChecked = false;

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Reveal.IsChecked = false;
        PasswordInput.Clear();
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.PasswordProvider = null;
        }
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
