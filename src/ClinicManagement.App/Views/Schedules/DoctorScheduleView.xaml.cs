using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Schedules;

namespace ClinicManagement.App.Views.Schedules;

public partial class DoctorScheduleView : UserControl
{
    public DoctorScheduleView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is DoctorScheduleViewModel vm)
        {
            await vm.LoadCommand.ExecuteAsync(null);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            DoctorScheduleShortcutHelp.Toggle();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is DoctorScheduleViewModel vm)
        {
            vm.LoadCommand.Execute(null);
            e.Handled = true;
        }
    }
}
