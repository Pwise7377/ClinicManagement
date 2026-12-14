using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Staff;

namespace ClinicManagement.App.Views.Staff;

public partial class StaffManagementView : UserControl
{
    public StaffManagementView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateResponsiveLayout(ActualWidth);
        if (DataContext is StaffManagementViewModel vm)
        {
            await vm.LoadAllCommand.ExecuteAsync(null);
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
            StaffShortcutHelp.Toggle();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && DataContext is StaffManagementViewModel vm)
        {
            var box = vm.IsDoctorsTab ? DoctorSearchBox : StaffSearchBox;
            box.Focus();
            box.SelectAll();
            e.Handled = true;
        }
    }

    private void OnDoctorSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is StaffManagementViewModel vm)
        {
            vm.LoadDoctorsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnStaffSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is StaffManagementViewModel vm)
        {
            vm.LoadStaffMembersCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDoctorGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is StaffManagementViewModel vm && vm.SelectedDoctor is not null)
        {
            vm.EditDoctorCommand.Execute(vm.SelectedDoctor);
        }
    }

    private void OnStaffGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is StaffManagementViewModel vm && vm.SelectedStaffMember is not null)
        {
            vm.EditStaffMemberCommand.Execute(vm.SelectedStaffMember);
        }
    }
}
