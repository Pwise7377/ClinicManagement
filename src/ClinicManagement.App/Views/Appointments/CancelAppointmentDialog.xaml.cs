using System.Windows;
using ClinicManagement.App.ViewModels.Appointments;

namespace ClinicManagement.App.Views.Appointments;

public partial class CancelAppointmentDialog : Window
{
    public CancelAppointmentDialog(CancelAppointmentViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => ReasonInput.Focus();
}
