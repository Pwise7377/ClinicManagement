using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Schedules;

namespace ClinicManagement.App.Views.Schedules;

public partial class DoctorMyShiftsView : UserControl
{
    public DoctorMyShiftsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateResponsiveLayout(ActualWidth);
        if (DataContext is DoctorMyShiftsViewModel vm)
        {
            await vm.LoadCommand.ExecuteAsync(null);
        }
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        KpiGrid.Columns = width < 880 ? 2 : 4;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            MyShiftsShortcutHelp.Toggle();
            e.Handled = true;
        }
    }
}
