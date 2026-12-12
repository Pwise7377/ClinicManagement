using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Billing;

namespace ClinicManagement.App.Views.Billing;

public partial class BillingView : UserControl
{
    public BillingView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is BillingViewModel viewModel && viewModel.LoadCommand.CanExecute(null))
        {
            await viewModel.LoadCommand.ExecuteAsync(null);
        }
    }

    private void OnInvoiceRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is BillingViewModel viewModel &&
            InvoicesGrid.SelectedItem is InvoiceSummaryRowViewModel row &&
            viewModel.OpenInvoiceInCashierCommand.CanExecute(row))
        {
            viewModel.OpenInvoiceInCashierCommand.Execute(row);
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
        }
    }
}
