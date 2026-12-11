using System.Windows;
using ClinicManagement.App.ViewModels.Billing;

namespace ClinicManagement.App.Views.Billing;

public partial class ProposeDiscountDialog : Window
{
    public ProposeDiscountDialog(ProposeDiscountViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => AmountInput.Focus();
}
