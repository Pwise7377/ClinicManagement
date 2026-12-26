using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClinicManagement.App.ViewModels.MedicalRecords;

namespace ClinicManagement.App.Views.MedicalRecords;

public partial class ExaminationView : UserControl
{
    public ExaminationView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ExaminationViewModel viewModel && viewModel.LoadQueueCommand.CanExecute(null))
        {
            await viewModel.LoadQueueCommand.ExecuteAsync(null);
        }
    }

    private async void OnQueueRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ExaminationViewModel viewModel &&
            QueueGrid.SelectedItem is DoctorQueueRowViewModel row &&
            viewModel.OpenExaminationCommand.CanExecute(row))
        {
            await viewModel.OpenExaminationCommand.ExecuteAsync(row);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ExaminationViewModel vm)
        {
            return;
        }

        if (e.Key == Key.F1)
        {
            if (vm.IsQueueView)
            {
                QueueShortcutHelp.Toggle();
            }
            else
            {
                ExamShortcutHelp.Toggle();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (QueueShortcutHelp.IsPopupOpen)
            {
                QueueShortcutHelp.Close();
                e.Handled = true;
                return;
            }

            if (ExamShortcutHelp.IsPopupOpen)
            {
                ExamShortcutHelp.Close();
                e.Handled = true;
                return;
            }

            // Sự kiện Preview tới đây trước các tab con, nên phải đóng gợi ý ở đây thay vì thoát khỏi hồ sơ.
            if (vm.IsExamView && (ServicesTab.CloseSuggestions() || PrescriptionTab.CloseSuggestions()))
            {
                e.Handled = true;
                return;
            }

            if (vm.IsExamView && vm.BackToQueueCommand.CanExecute(null))
            {
                _ = vm.BackToQueueCommand.ExecuteAsync(null);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F3)
        {
            if (vm.IsQueueView)
            {
                QueueSearchInput.Focus();
                QueueSearchInput.SelectAll();
                e.Handled = true;
            }
            else if (vm.IsExamView && vm.IsServicesTab)
            {
                ServicesTab.FocusServiceSearch();
                e.Handled = true;
            }
            else if (vm.IsExamView && vm.IsPrescriptionTab)
            {
                PrescriptionTab.FocusMedicineSearch();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F5 && vm.IsQueueView && vm.LoadQueueCommand.CanExecute(null))
        {
            _ = vm.LoadQueueCommand.ExecuteAsync(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F2)
        {
            if (vm.IsQueueView && vm.CallNextPatientCommand.CanExecute(null))
            {
                _ = vm.CallNextPatientCommand.ExecuteAsync(null);
                e.Handled = true;
            }
            else if (vm.IsExamView && vm.CompleteExaminationCommand.CanExecute(null))
            {
                _ = vm.CompleteExaminationCommand.ExecuteAsync(null);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.S && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && vm.IsExamView)
        {
            if (vm.Prescription.SavePrescriptionCommand.CanExecute(null))
            {
                _ = vm.Prescription.SavePrescriptionCommand.ExecuteAsync(null);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && vm.IsExamView)
        {
            if (vm.SaveDraftCommand.CanExecute(null))
            {
                _ = vm.SaveDraftCommand.ExecuteAsync(null);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.P && Keyboard.Modifiers == ModifierKeys.Control && vm.IsExamView)
        {
            if (vm.IsPrescriptionTab && vm.Prescription.PrintPrescriptionCommand.CanExecute(null))
            {
                vm.Prescription.PrintPrescriptionCommand.Execute(null);
                e.Handled = true;
            }
            else if (vm.PrintFollowUpSlipCommand.CanExecute(null))
            {
                vm.PrintFollowUpSlipCommand.Execute(null);
                e.Handled = true;
            }
        }
    }
}
