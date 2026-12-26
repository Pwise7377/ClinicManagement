using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.ViewModels.MedicalRecords;

namespace ClinicManagement.App.Views.MedicalRecords;

public partial class VisitServicesTabView : UserControl
{
    public VisitServicesTabView()
    {
        InitializeComponent();
    }

    private VisitServicesTabViewModel? ViewModel => DataContext as VisitServicesTabViewModel;

    public void FocusServiceSearch()
    {
        ServiceSearchInput.Focus();
        ServiceSearchInput.SelectAll();
        ViewModel?.OpenServiceSuggestions();
    }

    /// <summary>Đóng danh sách gợi ý nếu đang mở. Trả về true nếu đã đóng.</summary>
    public bool CloseSuggestions()
    {
        if (ViewModel is not { IsDropdownOpen: true } vm)
        {
            return false;
        }

        // Đưa focus về ô tìm trước: nhận focus sẽ mở lại danh sách, nên phải đóng sau cùng.
        ServiceSearchInput.Focus();
        vm.IsDropdownOpen = false;
        return true;
    }

    private void OnSearchInputFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Đang nhấn chuột thì để OnSearchInputMouseUp mở: ô nhập giữ chuột lúc nhấn sẽ làm danh sách tự đóng ngay.
        if (Mouse.LeftButton != MouseButtonState.Pressed)
        {
            ViewModel?.OpenServiceSuggestions();
        }
    }

    // Chờ ô nhập nhả chuột xong rồi mới mở, để danh sách nhận được cú click ra ngoài và tự đóng đúng lúc.
    private void OnSearchInputMouseUp(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ViewModel?.OpenServiceSuggestions());

    private void OnToggleDropdownClicked(object sender, RoutedEventArgs e)
    {
        if (!CloseSuggestions())
        {
            FocusServiceSearch();
        }
    }

    private void OnSuggestionClicked(object sender, MouseButtonEventArgs e) => PickSelectedSuggestion();

    private void OnSuggestionsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            PickSelectedSuggestion();
            e.Handled = true;
        }
    }

    private void PickSelectedSuggestion()
    {
        if (ServiceSuggestionsList.SelectedItem is OrderableServiceItem option)
        {
            SelectAndFocusQuantity(option);
        }
    }

    private void SelectAndFocusQuantity(OrderableServiceItem option)
    {
        ViewModel?.SelectServiceCommand.Execute(option);
        QuantityInput.Focus();
        QuantityInput.SelectAll();
    }

    private void OnSearchInputKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Down && vm.FilteredServices.Count > 0)
        {
            vm.IsDropdownOpen = true;
            ServiceSuggestionsList.SelectedIndex = 0;
            ServiceSuggestionsList.UpdateLayout();
            (ServiceSuggestionsList.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (vm.IsDropdownOpen && vm.SelectedService is null && vm.FilteredServices.Count > 0)
            {
                SelectAndFocusQuantity(vm.FilteredServices[0]);
            }
            else
            {
                AddAndReturnToSearch(vm);
            }

            e.Handled = true;
        }
    }

    private void OnQuantityInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel is { } vm)
        {
            AddAndReturnToSearch(vm);
            e.Handled = true;
        }
    }

    private void AddAndReturnToSearch(VisitServicesTabViewModel vm)
    {
        if (!vm.AddServiceCommand.CanExecute(null))
        {
            return;
        }

        vm.AddServiceCommand.Execute(null);
        if (!vm.HasPickerError)
        {
            ServiceSearchInput.Focus();
        }
    }

    // Ô số lượng để trống hoặc gõ chữ thì ViewModel giữ giá trị cũ; hiện lại giá trị đó khi rời ô.
    private void OnRowQuantityLostFocus(object sender, RoutedEventArgs e) =>
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
}
