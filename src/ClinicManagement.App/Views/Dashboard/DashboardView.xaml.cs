using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Dashboard;

namespace ClinicManagement.App.Views.Dashboard;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.LoadCommand.CanExecute(null))
        {
            await vm.LoadCommand.ExecuteAsync(null);
        }
    }

    private void OnDashboardSizeChanged(object sender, SizeChangedEventArgs e)
    {
        KpiGrid.Columns = e.NewSize.Width < 960 ? 2 : 4;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not DashboardViewModel vm)
        {
            return;
        }

        if (e.Key == Key.F1)
        {
            DashboardShortcutHelp.Toggle();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && DashboardShortcutHelp.IsPopupOpen)
        {
            DashboardShortcutHelp.Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            DoctorSearchInput.Focus();
            DoctorSearchInput.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5 && vm.LoadCommand.CanExecute(null))
        {
            _ = vm.LoadCommand.ExecuteAsync(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F7 && vm.ExportExcelCommand.CanExecute(null))
        {
            vm.ExportExcelCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.P && Keyboard.Modifiers == ModifierKeys.Control && vm.PrintReportCommand.CanExecute(null))
        {
            vm.PrintReportCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDataGridPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        e.Handled = true;
        var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = sender
        };
        MainScrollViewer.RaiseEvent(eventArg);
    }
}
