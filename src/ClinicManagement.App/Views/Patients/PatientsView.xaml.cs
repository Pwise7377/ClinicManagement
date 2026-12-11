using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Patients;

namespace ClinicManagement.App.Views.Patients;

public partial class PatientsView : UserControl
{
    public PatientsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is PatientsViewModel viewModel && viewModel.LoadCommand.CanExecute(null))
        {
            await viewModel.LoadCommand.ExecuteAsync(null);
        }
    }

    private async void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PatientsViewModel viewModel &&
            PatientsGrid.SelectedItem is PatientRowViewModel row &&
            viewModel.EditPatientCommand.CanExecute(row))
        {
            await viewModel.EditPatientCommand.ExecuteAsync(row);
        }
    }
}
