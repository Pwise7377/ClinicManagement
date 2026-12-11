using System.Windows;
using ClinicManagement.App.ViewModels.Authentication;

namespace ClinicManagement.App.Views.Authentication;

public partial class ChangePasswordDialog : Window
{
    private readonly ChangePasswordViewModel _viewModel;

    public ChangePasswordDialog(ChangePasswordViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();

        _viewModel = viewModel;
        _viewModel.CurrentPasswordProvider = () => CurrentPasswordInput.SecurePassword;
        _viewModel.NewPasswordProvider = () => NewPasswordInput.SecurePassword;
        _viewModel.ConfirmPasswordProvider = () => ConfirmPasswordInput.SecurePassword;
        DataContext = _viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => CurrentPasswordInput.Focus();

    private void OnAnyPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.ClearFeedback();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CurrentPasswordInput.Clear();
        NewPasswordInput.Clear();
        ConfirmPasswordInput.Clear();
        _viewModel.CurrentPasswordProvider = null;
        _viewModel.NewPasswordProvider = null;
        _viewModel.ConfirmPasswordProvider = null;
    }
}
