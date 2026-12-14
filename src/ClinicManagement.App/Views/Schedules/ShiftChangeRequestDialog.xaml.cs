using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Schedules;

namespace ClinicManagement.App.Views.Schedules;

public partial class ShiftChangeRequestDialog : Window
{
    public ShiftChangeRequestDialog(ShiftChangeRequestViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(460, SystemParameters.WorkArea.Height - 36);
        ReasonBox.Focus();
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
