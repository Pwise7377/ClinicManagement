using System.Windows;
using ClinicManagement.App.ViewModels.Appointments;

namespace ClinicManagement.App.Views.Appointments;

public partial class RescheduleAppointmentDialog : Window
{
    public RescheduleAppointmentDialog(RescheduleAppointmentViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
