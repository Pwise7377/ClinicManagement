using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Schedules;

namespace ClinicManagement.App.Views.Schedules;

public partial class DoctorAvailabilityView : UserControl
{
    public DoctorAvailabilityView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is DoctorAvailabilityViewModel vm)
        {
            await vm.LoadCommand.ExecuteAsync(null);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            AvailabilityShortcutHelp.Toggle();
            e.Handled = true;
        }
    }
}
