using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Catalogs;

namespace ClinicManagement.App.Views.Catalogs;

public partial class ServiceFormDialog : Window
{
    public ServiceFormDialog(ServiceFormViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 36);
        ServiceNameBox.Focus();
        ServiceNameBox.SelectAll();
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
