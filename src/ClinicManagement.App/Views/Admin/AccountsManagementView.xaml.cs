using System.Windows;
using System.Windows.Controls;
using ClinicManagement.App.ViewModels.Admin;

namespace ClinicManagement.App.Views.Admin;

public partial class AccountsManagementView : UserControl
{
    public AccountsManagementView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AccountsManagementViewModel viewModel && viewModel.LoadAccountsCommand.CanExecute(null))
        {
            await viewModel.LoadAccountsCommand.ExecuteAsync(null);
        }
    }
}
