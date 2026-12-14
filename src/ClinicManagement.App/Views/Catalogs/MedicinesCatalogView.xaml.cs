using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.Catalogs;

namespace ClinicManagement.App.Views.Catalogs;

public partial class MedicinesCatalogView : UserControl
{
    public MedicinesCatalogView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateResponsiveLayout(ActualWidth);
        if (DataContext is MedicinesCatalogViewModel vm)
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
            MedicinesShortcutHelp.Toggle();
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
        if (e.Key == Key.Enter && DataContext is MedicinesCatalogViewModel vm)
        {
            vm.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnGridMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MedicinesCatalogViewModel vm && vm.SelectedMedicine is not null)
        {
            vm.EditMedicineCommand.Execute(vm.SelectedMedicine);
        }
    }
}
