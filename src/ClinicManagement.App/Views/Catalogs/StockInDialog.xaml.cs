using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Catalogs;

namespace ClinicManagement.App.Views.Catalogs;

public partial class StockInDialog : Window
{
    public StockInDialog(StockInViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 36);
        QuantityBox.Focus();
        QuantityBox.SelectAll();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }
}
