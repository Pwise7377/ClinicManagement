using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Staff;

namespace ClinicManagement.App.Views.Staff;

public partial class LinkAccountDialog : Window
{
    public LinkAccountDialog(LinkAccountViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 36);
        AccountComboBox.Focus();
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
