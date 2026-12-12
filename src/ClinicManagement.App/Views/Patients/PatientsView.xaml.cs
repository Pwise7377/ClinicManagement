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

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PatientsGrid.SelectedItem is PatientRowViewModel && DetailFullNameInput.IsVisible && DetailFullNameInput.IsEnabled)
        {
            DetailFullNameInput.Focus();
            DetailFullNameInput.SelectAll();
        }
    }

    private void OnShortcutHelpClicked(object sender, RoutedEventArgs e)
    {
        ShortcutHelpPopup.IsOpen = !ShortcutHelpPopup.IsOpen;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            ShortcutHelpPopup.IsOpen = !ShortcutHelpPopup.IsOpen;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && ShortcutHelpPopup.IsOpen)
        {
            ShortcutHelpPopup.IsOpen = false;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            SearchInput.Focus();
            SearchInput.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (DataContext is PatientsViewModel viewModel && viewModel.Detail.SaveCommand.CanExecute(null))
            {
                _ = viewModel.Detail.SaveCommand.ExecuteAsync(null);
                e.Handled = true;
            }
        }
    }
}
