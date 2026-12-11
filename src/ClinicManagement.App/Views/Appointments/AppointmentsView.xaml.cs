using System.Windows;
using System.Windows.Controls;
using ClinicManagement.App.ViewModels.Appointments;

namespace ClinicManagement.App.Views.Appointments;

public partial class AppointmentsView : UserControl
{
    public AppointmentsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AppointmentsViewModel viewModel && viewModel.LoadCommand.CanExecute(null))
        {
            await viewModel.LoadCommand.ExecuteAsync(null);
        }
    }
}
