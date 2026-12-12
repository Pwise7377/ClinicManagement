using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            ShortcutHelp.Toggle();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && ShortcutHelp.IsPopupOpen)
        {
            ShortcutHelp.Close();
            e.Handled = true;
        }
    }
}
