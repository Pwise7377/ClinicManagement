using System.Windows;
using ClinicManagement.App.ViewModels.Patients;

namespace ClinicManagement.App.Views.Patients;

public partial class PatientFormDialog : Window
{
    public PatientFormDialog(PatientFormViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => FullNameInput.Focus();
}
