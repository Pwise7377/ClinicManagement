using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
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

    /// <summary>Đóng danh sách gợi ý nếu đang mở. Trả về true nếu đã đóng.</summary>
    public bool CloseSuggestions()
    {
        if (DataContext is not PrescriptionTabViewModel { IsDropdownOpen: true } vm)
        {
            return false;
        }

        // Đưa focus về ô tìm trước: nhận focus sẽ mở lại danh sách, nên phải đóng sau cùng.
        MedicineSearchInput.Focus();
        vm.IsDropdownOpen = false;
        return true;
    }

    private void OnSearchInputFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Đang nhấn chuột thì để OnSearchInputMouseUp mở: ô nhập giữ chuột lúc nhấn sẽ làm danh sách tự đóng ngay.
        if (Mouse.LeftButton != MouseButtonState.Pressed && DataContext is PrescriptionTabViewModel vm)
        {
            vm.OpenMedicineSuggestions();
        }
    }

    // Chờ ô nhập nhả chuột xong rồi mới mở, để danh sách nhận được cú click ra ngoài và tự đóng đúng lúc.
    private void OnSearchInputMouseUp(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (DataContext as PrescriptionTabViewModel)?.OpenMedicineSuggestions());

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
