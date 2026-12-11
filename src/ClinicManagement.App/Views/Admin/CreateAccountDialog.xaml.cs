using System.Windows;
using ClinicManagement.App.ViewModels.Admin;

namespace ClinicManagement.App.Views.Admin;

public partial class CreateAccountDialog : Window
{
    private readonly CreateAccountViewModel _viewModel;

    public CreateAccountDialog(CreateAccountViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();

        _viewModel = viewModel;
        _viewModel.PasswordProvider = () => PasswordInput.SecurePassword;
        _viewModel.ConfirmPasswordProvider = () => ConfirmPasswordInput.SecurePassword;
        DataContext = _viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => UsernameInput.Focus();

    private void OnAnyPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.ClearFeedback();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        PasswordInput.Clear();
        ConfirmPasswordInput.Clear();
        _viewModel.PasswordProvider = null;
        _viewModel.ConfirmPasswordProvider = null;
    }
}
