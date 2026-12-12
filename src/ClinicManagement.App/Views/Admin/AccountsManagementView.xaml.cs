using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            ShortcutHelp.Toggle();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && ShortcutHelp.IsPopupOpen)
        {
            ShortcutHelp.Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            SearchInput.Focus();
            SearchInput.SelectAll();
            e.Handled = true;
        }
    }
}
