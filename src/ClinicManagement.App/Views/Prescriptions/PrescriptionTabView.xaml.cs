using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Prescriptions;

namespace ClinicManagement.App.Views.Prescriptions;

public partial class PrescriptionTabView : UserControl
{
    public PrescriptionTabView()
    {
        InitializeComponent();
    }

    public void FocusMedicineSearch()
    {
        MedicineSearchInput.Focus();
        MedicineSearchInput.SelectAll();
        if (DataContext is PrescriptionTabViewModel vm)
        {
            vm.OpenMedicineSuggestions();
        }
    }

    private void OnSearchInputFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is PrescriptionTabViewModel vm)
        {
            vm.OpenMedicineSuggestions();
        }
    }

    private void OnSearchInputMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PrescriptionTabViewModel vm)
        {
            vm.OpenMedicineSuggestions();
        }
    }

    private void OnToggleDropdownClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PrescriptionTabViewModel vm)
        {
            return;
        }

        if (vm.IsDropdownOpen)
        {
            vm.IsDropdownOpen = false;
        }
        else
        {
            vm.OpenMedicineSuggestions();
            MedicineSearchInput.Focus();
        }
    }

    private void OnSuggestionClicked(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not PrescriptionTabViewModel vm)
        {
            return;
        }

        if (MedicineSuggestionsList.SelectedItem is MedicinePickerOptionViewModel option)
        {
            vm.SelectMedicineCommand.Execute(option);
            QuantityInput.Focus();
            QuantityInput.SelectAll();
        }
    }

    private void OnSearchInputKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not PrescriptionTabViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Down && vm.FilteredMedicines.Count > 0)
        {
            vm.IsDropdownOpen = true;
            MedicineSuggestionsList.Focus();
            if (MedicineSuggestionsList.SelectedIndex < 0)
            {
                MedicineSuggestionsList.SelectedIndex = 0;
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && vm.IsDropdownOpen)
        {
            vm.IsDropdownOpen = false;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (vm.IsDropdownOpen && vm.SelectedMedicine is null && vm.FilteredMedicines.Count > 0)
            {
                vm.SelectMedicineCommand.Execute(vm.FilteredMedicines[0]);
                QuantityInput.Focus();
                QuantityInput.SelectAll();
            }
            else if (vm.AddMedicineCommand.CanExecute(null))
            {
                vm.AddMedicineCommand.Execute(null);
                MedicineSearchInput.Focus();
            }
            e.Handled = true;
        }
    }

    private void OnDraftInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter &&
            DataContext is PrescriptionTabViewModel vm &&
            vm.AddMedicineCommand.CanExecute(null))
        {
            vm.AddMedicineCommand.Execute(null);
            MedicineSearchInput.Focus();
            e.Handled = true;
        }
    }
}
