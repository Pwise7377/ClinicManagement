using System.Windows;
using ClinicManagement.App.ViewModels.Appointments;

namespace ClinicManagement.App.Views.Appointments;

public partial class CreateAppointmentDialog : Window
{
    public CreateAppointmentDialog(CreateAppointmentViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 36);
        if (DataContext is CreateAppointmentViewModel viewModel &&
            viewModel.InitializeCommand.CanExecute(null))
        {
            await viewModel.InitializeCommand.ExecuteAsync(null);
        }
    }
}
