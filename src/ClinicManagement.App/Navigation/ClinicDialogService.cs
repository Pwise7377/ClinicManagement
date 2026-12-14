using System.Windows;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Catalogs;
using ClinicManagement.App.Services.Dashboard;
using ClinicManagement.App.Services.Finance;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;
using ClinicManagement.App.Services.Schedules;
using ClinicManagement.App.Services.Staff;
using ClinicManagement.App.ViewModels.Admin;
using ClinicManagement.App.ViewModels.Appointments;
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.ViewModels.Billing;
using ClinicManagement.App.ViewModels.Catalogs;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.ViewModels.Schedules;
using ClinicManagement.App.ViewModels.Staff;
using ClinicManagement.App.Views.Admin;
using ClinicManagement.App.Views.Appointments;
using ClinicManagement.App.Views.Authentication;
using ClinicManagement.App.Views.Billing;
using ClinicManagement.App.Views.Catalogs;
using ClinicManagement.App.Views.Dashboard;
using ClinicManagement.App.Views.Finance;
using ClinicManagement.App.Views.MedicalRecords;
using ClinicManagement.App.Views.Patients;
using ClinicManagement.App.Views.Prescriptions;
using ClinicManagement.App.Views.Schedules;
using ClinicManagement.App.Views.Staff;

namespace ClinicManagement.App.Navigation;

/// <summary>
/// Coordinates modal forms, print preview windows, and confirmation prompts cleanly outside ViewModels and App.xaml.cs.
/// </summary>
public sealed class ClinicDialogService
{
    private readonly Func<Window?> _getOwnerWindow;
    private readonly ISessionContext _sessionContext;

    public ClinicDialogService(Func<Window?> getOwnerWindow, ISessionContext sessionContext)
    {
        _getOwnerWindow = getOwnerWindow ?? throw new ArgumentNullException(nameof(getOwnerWindow));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
    }

    public bool ConfirmAction(string title, string message) =>
        MessageBox.Show(
            _getOwnerWindow(),
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void OpenChangePasswordDialog(IAuthService authService)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return;
        }

        string? successMessage = null;
        ChangePasswordDialog? dialog = null;
        var viewModel = new ChangePasswordViewModel(authService, session.Username, message =>
        {
            successMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new ChangePasswordDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(successMessage))
        {
            MessageBox.Show(
                _getOwnerWindow(),
                successMessage,
                "Đổi mật khẩu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    public string? OpenCreateAccountDialog(IAccountManagementService accountManagementService)
    {
        string? createdMessage = null;
        CreateAccountDialog? dialog = null;
        var viewModel = new CreateAccountViewModel(accountManagementService, message =>
        {
            createdMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new CreateAccountDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? createdMessage : null;
    }

    public void OpenDashboardPrintPreview(DashboardSnapshot snapshot, string preparedBy) =>
        ShowOwnedDialog(new DashboardPrintPreviewDialog(snapshot, preparedBy));

    public void OpenPrescriptionPrintPreview(
        ExaminationSessionDetail session,
        int? prescriptionId,
        string diagnosis,
        string doctorNote,
        DateOnly? followUpDate,
        IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine> lines) =>
        ShowOwnedDialog(new PrescriptionPrintPreviewDialog(session, prescriptionId, diagnosis, doctorNote, followUpDate, lines));

    public void OpenVisitRecordDetailDialog(VisitRecordDetail visit) =>
        ShowOwnedDialog(new VisitRecordDetailDialog(visit));

    public void OpenFollowUpPrintPreview(
        ExaminationSessionDetail session,
        string diagnosis,
        string note,
        DateOnly followUpDate) =>
        ShowOwnedDialog(new FollowUpPrintPreviewDialog(session, diagnosis, note, followUpDate));

    public async Task OpenClinicalVisitDetailAsync(IMedicalRecordService medicalRecordService, int visitId)
    {
        var visit = await medicalRecordService.GetVisitDetailAsync(visitId);
        if (visit is null)
        {
            MessageBox.Show(
                _getOwnerWindow(),
                $"Chưa có chi tiết hồ sơ bệnh án lâm sàng cho lượt khám #{visitId}.",
                "Chi tiết hồ sơ bệnh án",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenVisitRecordDetailDialog(visit);
    }

    public void OpenInvoicePrintPreview(InvoiceDetail invoice) =>
        ShowOwnedDialog(new InvoicePrintPreviewDialog(invoice));

    public string? OpenProposeDiscountDialog(IBillingService billingService, InvoiceDetail invoice)
    {
        string? message = null;
        ProposeDiscountDialog? dialog = null;
        var viewModel = new ProposeDiscountViewModel(billingService, invoice, resultMessage =>
        {
            message = resultMessage;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new ProposeDiscountDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    public string? OpenCreateAppointmentDialog(
        IAppointmentService appointmentService,
        AppointmentLookups lookups,
        DateTime? suggestedStartTime,
        int? preferredDoctorId,
        int? preselectedPatientId = null)
    {
        string? message = null;
        CreateAppointmentDialog? dialog = null;
        var viewModel = new CreateAppointmentViewModel(
            appointmentService,
            lookups,
            suggestedStartTime,
            preferredDoctorId,
            preselectedPatientId,
            resultMessage =>
            {
                message = resultMessage;
                if (dialog is not null)
                {
                    dialog.DialogResult = true;
                }
            });

        dialog = new CreateAppointmentDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    public string? OpenRescheduleAppointmentDialog(
        IAppointmentService appointmentService,
        AppointmentListItem existing,
        AppointmentLookups lookups,
        DateTime? suggestedStartTime)
    {
        string? message = null;
        RescheduleAppointmentDialog? dialog = null;
        var viewModel = new RescheduleAppointmentViewModel(
            appointmentService,
            existing,
            lookups,
            suggestedStartTime,
            resultMessage =>
            {
                message = resultMessage;
                if (dialog is not null)
                {
                    dialog.DialogResult = true;
                }
            });

        dialog = new RescheduleAppointmentDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    public string? OpenCancelAppointmentDialog(
        IAppointmentService appointmentService,
        AppointmentListItem existing)
    {
        var session = _sessionContext.CurrentSession;
        var recordedBy = session is not null
            ? $"{session.FullName} ({session.Role})"
            : "Tài khoản xem thử (Lễ tân)";

        string? message = null;
        CancelAppointmentDialog? dialog = null;
        var viewModel = new CancelAppointmentViewModel(
            appointmentService,
            existing,
            recordedBy,
            resultMessage =>
            {
                message = resultMessage;
                if (dialog is not null)
                {
                    dialog.DialogResult = true;
                }
            });

        dialog = new CancelAppointmentDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    public void OpenPatientListPrintPreview(IReadOnlyList<PatientListItem> patients, string filterDescription) =>
        ShowOwnedDialog(new PatientListPrintPreviewDialog(patients, filterDescription));

    public string? OpenPatientFormDialog(
        IPatientService patientService,
        PatientLookups lookups,
        bool canEditTier,
        PatientListItem? existing,
        string? updatedBy = null)
    {
        string? savedMessage = null;
        PatientFormDialog? dialog = null;
        var viewModel = new PatientFormViewModel(patientService, lookups, canEditTier, existing, message =>
        {
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        }, updatedBy);

        dialog = new PatientFormDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? savedMessage : null;
    }

    public (ClinicServiceItem? Saved, string? Message) OpenServiceFormDialog(
        IClinicCatalogService catalogService,
        ClinicServiceItem? existing,
        IReadOnlyList<string> suggestedCategories)
    {
        ClinicServiceItem? saved = null;
        string? savedMessage = null;
        ServiceFormDialog? dialog = null;

        var viewModel = new ServiceFormViewModel(catalogService, existing, suggestedCategories, (item, message) =>
        {
            saved = item;
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new ServiceFormDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    public (MedicineInventoryItem? Saved, string? Message) OpenMedicineFormDialog(
        IClinicCatalogService catalogService,
        MedicineInventoryItem? existing,
        IReadOnlyList<string> suggestedUnits)
    {
        MedicineInventoryItem? saved = null;
        string? savedMessage = null;
        MedicineFormDialog? dialog = null;

        var viewModel = new MedicineFormViewModel(catalogService, existing, suggestedUnits, (item, message) =>
        {
            saved = item;
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new MedicineFormDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    public (MedicineInventoryItem? Saved, string? Message) OpenStockInDialog(
        IClinicCatalogService catalogService,
        MedicineInventoryItem medicine)
    {
        MedicineInventoryItem? saved = null;
        string? savedMessage = null;
        StockInDialog? dialog = null;

        var viewModel = new StockInViewModel(catalogService, medicine, (item, message) =>
        {
            saved = item;
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new StockInDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    public (DoctorListItem? Saved, string? Message) OpenDoctorFormDialog(
        IStaffManagementService staffService,
        DoctorListItem? existing)
    {
        var specialties = staffService.GetSpecialtyOptionsAsync().GetAwaiter().GetResult();
        var accounts = staffService.GetLinkableAccountsAsync(AccountRoles.Doctor, existing?.AccountId).GetAwaiter().GetResult();

        DoctorListItem? saved = null;
        string? savedMessage = null;
        DoctorFormDialog? dialog = null;

        var viewModel = new DoctorFormViewModel(staffService, existing, specialties, accounts, (item, message) =>
        {
            saved = item;
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new DoctorFormDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    public (StaffMemberListItem? Saved, string? Message) OpenStaffMemberFormDialog(
        IStaffManagementService staffService,
        StaffMemberListItem? existing)
    {
        var initialRole = existing?.Role ?? AccountRoles.Receptionist;
        var accounts = staffService.GetLinkableAccountsAsync(initialRole, existing?.AccountId).GetAwaiter().GetResult();

        StaffMemberListItem? saved = null;
        string? savedMessage = null;
        StaffMemberFormDialog? dialog = null;

        var viewModel = new StaffMemberFormViewModel(staffService, existing, accounts, (item, message) =>
        {
            saved = item;
            savedMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new StaffMemberFormDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    public (bool Saved, string? Message) OpenLinkAccountDialog(
        IStaffManagementService staffService,
        bool isDoctor,
        int targetId,
        string code,
        string fullName,
        string requiredRole,
        int? currentAccountId,
        string? currentUsername)
    {
        var accounts = staffService.GetLinkableAccountsAsync(requiredRole, currentAccountId).GetAwaiter().GetResult();

        string? savedMessage = null;
        LinkAccountDialog? dialog = null;

        var viewModel = new LinkAccountViewModel(
            staffService,
            isDoctor,
            targetId,
            code,
            fullName,
            requiredRole,
            currentAccountId,
            currentUsername,
            accounts,
            message =>
            {
                savedMessage = message;
                if (dialog is not null)
                {
                    dialog.DialogResult = true;
                }
            });

        dialog = new LinkAccountDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (true, savedMessage) : (false, null);
    }

    public (WorkShiftItem? Created, string? Message) OpenAssignShiftDialog(
        IWorkScheduleService scheduleService,
        string approverName,
        DateOnly defaultDate)
    {
        var doctors = scheduleService.GetDoctorOptionsAsync().GetAwaiter().GetResult();
        WorkShiftItem? created = null;
        string? message = null;
        AssignShiftDialog? dialog = null;

        var viewModel = new AssignShiftViewModel(scheduleService, doctors, approverName, defaultDate, (item, msg) =>
        {
            created = item;
            message = msg;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new AssignShiftDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (created, message) : (null, null);
    }

    public (WorkShiftItem? Updated, string? Message) OpenShiftChangeRequestDialog(
        IWorkScheduleService scheduleService,
        WorkShiftItem shift)
    {
        WorkShiftItem? updated = null;
        string? message = null;
        ShiftChangeRequestDialog? dialog = null;

        var viewModel = new ShiftChangeRequestViewModel(scheduleService, shift, (item, msg) =>
        {
            updated = item;
            message = msg;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new ShiftChangeRequestDialog(viewModel)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? (updated, message) : (null, null);
    }

    public string? OpenRejectDiscountDialog(DiscountApprovalItem item)
    {
        var dialog = new RejectDiscountDialog(item)
        {
            Owner = _getOwnerWindow()
        };

        return dialog.ShowDialog() == true ? dialog.RejectReason : null;
    }

    public void OpenDoctorIncomePrintPreview(DoctorIncomeReportSnapshot snapshot, string preparedBy) =>
        ShowOwnedDialog(new DoctorIncomePrintPreviewDialog(snapshot, preparedBy));

    private void ShowOwnedDialog(Window dialog)
    {
        dialog.Owner = _getOwnerWindow();
        dialog.ShowDialog();
    }
}
