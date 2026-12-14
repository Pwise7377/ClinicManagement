using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Catalogs;
using ClinicManagement.App.Services.Dashboard;
using ClinicManagement.App.Services.Export;
using ClinicManagement.App.Services.Finance;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;
using ClinicManagement.App.Services.Schedules;
using ClinicManagement.App.Services.Settings;
using ClinicManagement.App.Services.Staff;
using ClinicManagement.App.ViewModels;
using ClinicManagement.App.ViewModels.Admin;
using ClinicManagement.App.ViewModels.Appointments;
using ClinicManagement.App.ViewModels.Billing;
using ClinicManagement.App.ViewModels.Catalogs;
using ClinicManagement.App.ViewModels.Dashboard;
using ClinicManagement.App.ViewModels.Finance;
using ClinicManagement.App.ViewModels.MedicalRecords;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.ViewModels.Schedules;
using ClinicManagement.App.ViewModels.Settings;
using ClinicManagement.App.ViewModels.Staff;

namespace ClinicManagement.App.Navigation;

/// <summary>
/// Resolves navigation module IDs into their corresponding ViewModels with service-layer authorization checks,
/// keeping App.xaml.cs clean and focused on application lifecycle.
/// </summary>
public sealed class ShellModuleFactory
{
    private readonly ISessionContext _sessionContext;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAccountManagementService _accountManagementService;
    private readonly IPatientService _patientService;
    private readonly IInsuranceLookupService _insuranceLookupService;
    private readonly IAppointmentService _appointmentService;
    private readonly IBillingService _billingService;
    private readonly IMedicalRecordService _medicalRecordService;
    private readonly IPrescriptionService _prescriptionService;
    private readonly IDashboardService _dashboardService;
    private readonly IClinicCatalogService _catalogService;
    private readonly IStaffManagementService _staffService;
    private readonly IWorkScheduleService _workScheduleService;
    private readonly IFinanceService _financeService;
    private readonly INotificationService _notificationService;
    private readonly IUserSettingsService _userSettingsService;
    private readonly ClinicDialogService _dialogService;
    private readonly ClinicExportService _exportService;

    public ShellModuleFactory(
        ISessionContext sessionContext,
        IAuthorizationService authorizationService,
        IAccountManagementService accountManagementService,
        IPatientService patientService,
        IInsuranceLookupService insuranceLookupService,
        IAppointmentService appointmentService,
        IBillingService billingService,
        IMedicalRecordService medicalRecordService,
        IPrescriptionService prescriptionService,
        IDashboardService dashboardService,
        IClinicCatalogService catalogService,
        IStaffManagementService staffService,
        IWorkScheduleService workScheduleService,
        IFinanceService financeService,
        INotificationService notificationService,
        IUserSettingsService userSettingsService,
        ClinicDialogService dialogService,
        ClinicExportService exportService)
    {
        _sessionContext = sessionContext;
        _authorizationService = authorizationService;
        _accountManagementService = accountManagementService;
        _patientService = patientService;
        _insuranceLookupService = insuranceLookupService;
        _appointmentService = appointmentService;
        _billingService = billingService;
        _medicalRecordService = medicalRecordService;
        _prescriptionService = prescriptionService;
        _dashboardService = dashboardService;
        _catalogService = catalogService;
        _staffService = staffService;
        _workScheduleService = workScheduleService;
        _financeService = financeService;
        _notificationService = notificationService;
        _userSettingsService = userSettingsService;
        _dialogService = dialogService;
        _exportService = exportService;
    }

    public object ResolveAuthorizedModule(
        NavigationItem item,
        Func<MainViewModel?> getActiveShell,
        Action onChangePassword,
        Action onLogout)
    {
        if (!_authorizationService.CanAccessModule(item.Id))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền truy cập phân hệ này.");
        }

        if (string.Equals(item.Id, "overview", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewDashboard);
            var currentUserName = _sessionContext.CurrentSession?.FullName ?? "Quản trị viên hệ thống";
            return CreateDashboardViewModel(_dashboardService, currentUserName);
        }

        if (string.Equals(item.Id, "specialties", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageSpecialties);
            return CreateSpecialtiesViewModel(_catalogService);
        }

        if (string.Equals(item.Id, "services", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);
            return CreateServicesCatalogViewModel(_catalogService);
        }

        if (string.Equals(item.Id, "medicines", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);
            return CreateMedicinesCatalogViewModel(_catalogService);
        }

        if (string.Equals(item.Id, "staff", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);
            return CreateStaffManagementViewModel(_staffService);
        }

        if (string.Equals(item.Id, "shifts", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageWorkShifts);
            var approverName = _sessionContext.CurrentSession?.FullName ?? "Quản trị viên";
            return CreateAdminShiftsViewModel(_workScheduleService, approverName);
        }

        if (string.Equals(item.Id, "discounts", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ApproveManualDiscount);
            var reviewerName = _sessionContext.CurrentSession?.FullName ?? "Quản trị viên";
            return CreateDiscountApprovalsViewModel(_financeService, reviewerName);
        }

        if (string.Equals(item.Id, "income", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewDoctorIncomeReport);
            var preparedBy = _sessionContext.CurrentSession?.FullName ?? "Quản trị viên";
            return CreateDoctorIncomeReportViewModel(_financeService, preparedBy);
        }

        if (string.Equals(item.Id, "doctor-schedule", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);
            return CreateDoctorScheduleViewModel(
                _workScheduleService,
                () => NavigateToModule(getActiveShell(), "appointments"));
        }

        if (string.Equals(item.Id, "availability", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.RegisterAvailability);
            var session = _sessionContext.CurrentSession;
            return CreateDoctorAvailabilityViewModel(
                _workScheduleService,
                doctorId: session?.DoctorId ?? 1,
                doctorDisplayName: session?.FullName ?? "Bác sĩ");
        }

        if (string.Equals(item.Id, "my-shifts", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewWorkShifts);
            var session = _sessionContext.CurrentSession;
            return CreateDoctorMyShiftsViewModel(
                _workScheduleService,
                doctorId: session?.DoctorId ?? 1,
                doctorDisplayName: session?.FullName ?? "Bác sĩ");
        }

        if (string.Equals(item.Id, "accounts", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageAccounts);
            return new AccountsManagementViewModel(
                _accountManagementService,
                _sessionContext,
                () => _dialogService.OpenCreateAccountDialog(_accountManagementService),
                _dialogService.ConfirmAction);
        }

        if (string.Equals(item.Id, "patients", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
            var activeShell = getActiveShell();
            var currentUserName = _sessionContext.CurrentSession?.FullName ?? "Nhân viên tiếp đón";
            var canNavigateAppointments = activeShell?.NavigationItems
                .Any(nav => string.Equals(nav.Id, "appointments", StringComparison.Ordinal)) == true;
            var canViewClinicalDetails = _authorizationService.HasPermission(ClinicPermission.ViewClinicalDetails);

            return CreatePatientsViewModel(
                _patientService,
                _insuranceLookupService,
                canManagePatients: _authorizationService.HasPermission(ClinicPermission.ManagePatients),
                canEditTier: _authorizationService.HasPermission(ClinicPermission.ManagePatientTiers),
                canViewClinicalDetails: canViewClinicalDetails,
                currentUserDisplayName: currentUserName,
                bookAppointmentForPatient: canNavigateAppointments
                    ? _ => NavigateToModule(getActiveShell(), "appointments")
                    : null,
                openClinicalVisitAsync: canViewClinicalDetails
                    ? visitId => _dialogService.OpenClinicalVisitDetailAsync(_medicalRecordService, visitId)
                    : null);
        }

        if (string.Equals(item.Id, "examination", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewOwnAppointments);
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewClinicalDetails);
            return CreateExaminationViewModel(_medicalRecordService, _prescriptionService);
        }

        if (string.Equals(item.Id, "appointments", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageAppointments);
            return CreateAppointmentsViewModel(
                _appointmentService,
                canManageAppointments: _authorizationService.HasPermission(ClinicPermission.ManageAppointments));
        }

        if (string.Equals(item.Id, "invoices", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ManageInvoices);
            var cashierName = _sessionContext.CurrentSession?.FullName ?? "Lễ tân thu ngân";
            return CreateBillingViewModel(_billingService, cashierName);
        }

        if (string.Equals(item.Id, "settings", StringComparison.Ordinal))
        {
            var session = _sessionContext.CurrentSession
                ?? throw new UnauthorizedAccessException("Phiên đăng nhập không hợp lệ.");
            var moduleTitles = getActiveShell()?.NavigationItems.Select(n => n.Title).ToList() ?? [];
            return CreateSettingsViewModel(
                session.ShellRole,
                session.FullName,
                session.Username,
                moduleTitles,
                onChangePassword,
                onLogout);
        }

        return item;
    }

#if DEBUG
    public MainViewModel CreatePreviewShell(ShellRole role, string? initialModuleId)
    {
        var previewPatientService = new InMemoryPatientService(authorizationService: null);
        var previewInsuranceService = new MockInsuranceLookupService();
        var previewAppointmentService = new InMemoryAppointmentService(authorizationService: null);
        var previewBillingService = new InMemoryBillingService(authorizationService: null, _notificationService);
        var previewMedicalRecordService = new InMemoryMedicalRecordService(sessionContext: null, authorizationService: null);
        var previewPrescriptionService = new InMemoryPrescriptionService(authorizationService: null);
        var previewDashboardService = new InMemoryDashboardService(authorizationService: null);
        var previewCatalogService = new InMemoryClinicCatalogService(authorizationService: null);
        var previewStaffService = new InMemoryStaffManagementService(authorizationService: null);
        var previewScheduleService = new InMemoryWorkScheduleService(sessionContext: null, authorizationService: null, _notificationService);
        var previewFinanceService = new InMemoryFinanceService(authorizationService: null, _notificationService);
        var previewUserName = role switch
        {
            ShellRole.Admin => "Quản trị viên (Xem thử)",
            ShellRole.Doctor => "Bác sĩ (Xem thử)",
            _ => "Lễ tân (Xem thử)"
        };

        MainViewModel? previewShell = null;
        previewShell = new MainViewModel(
            role,
            previewUserName,
            item => item.Id switch
            {
                "overview" when role == ShellRole.Admin => CreateDashboardViewModel(previewDashboardService, previewUserName),
                "specialties" when role == ShellRole.Admin => CreateSpecialtiesViewModel(previewCatalogService),
                "services" when role == ShellRole.Admin => CreateServicesCatalogViewModel(previewCatalogService),
                "medicines" when role == ShellRole.Admin => CreateMedicinesCatalogViewModel(previewCatalogService),
                "staff" when role == ShellRole.Admin => CreateStaffManagementViewModel(previewStaffService),
                "shifts" when role == ShellRole.Admin => CreateAdminShiftsViewModel(previewScheduleService, previewUserName),
                "discounts" when role == ShellRole.Admin => CreateDiscountApprovalsViewModel(previewFinanceService, previewUserName),
                "income" when role == ShellRole.Admin => CreateDoctorIncomeReportViewModel(previewFinanceService, previewUserName),
                "doctor-schedule" when role == ShellRole.Receptionist => CreateDoctorScheduleViewModel(
                    previewScheduleService,
                    () => NavigateToModule(previewShell, "appointments")),
                "availability" when role == ShellRole.Doctor => CreateDoctorAvailabilityViewModel(
                    previewScheduleService,
                    doctorId: 1,
                    doctorDisplayName: "BS. Nguyễn Văn An"),
                "my-shifts" when role == ShellRole.Doctor => CreateDoctorMyShiftsViewModel(
                    previewScheduleService,
                    doctorId: 1,
                    doctorDisplayName: "BS. Nguyễn Văn An"),
                "patients" => CreatePatientsViewModel(
                    previewPatientService,
                    previewInsuranceService,
                    canManagePatients: role is ShellRole.Admin or ShellRole.Receptionist,
                    canEditTier: role == ShellRole.Admin,
                    canViewClinicalDetails: role is ShellRole.Admin or ShellRole.Doctor,
                    currentUserDisplayName: previewUserName,
                    bookAppointmentForPatient: role == ShellRole.Receptionist
                        ? _ => NavigateToModule(previewShell, "appointments")
                        : null,
                    openClinicalVisitAsync: role is ShellRole.Admin or ShellRole.Doctor
                        ? visitId => _dialogService.OpenClinicalVisitDetailAsync(previewMedicalRecordService, visitId)
                        : null),
                "appointments" => CreateAppointmentsViewModel(
                    previewAppointmentService,
                    canManageAppointments: role is ShellRole.Admin or ShellRole.Receptionist),
                "invoices" => CreateBillingViewModel(previewBillingService, previewUserName),
                "examination" => CreateExaminationViewModel(previewMedicalRecordService, previewPrescriptionService),
                "settings" => CreateSettingsViewModel(
                    role,
                    previewUserName,
                    username: string.Empty,
                    moduleTitles: previewShell?.NavigationItems.Select(n => n.Title).ToList() ?? [],
                    onChangePassword: null,
                    onLogout: null),
                _ => item
            },
            notificationService: _notificationService,
            doctorId: role == ShellRole.Doctor ? 1 : null,
            onToggleThemeMode: () =>
            {
                var current = _userSettingsService.Current;
                var nextMode = current.IsDarkMode ? ThemeModes.Light : ThemeModes.Dark;
                _userSettingsService.Save(current with { ThemeMode = nextMode });
            });

        if (!string.IsNullOrWhiteSpace(initialModuleId))
        {
            previewShell.NavigateToModuleId(initialModuleId);
        }

        return previewShell;
    }
#endif

    private static void NavigateToModule(MainViewModel? shellViewModel, string moduleId) =>
        shellViewModel?.NavigateToModuleId(moduleId);

    private SettingsViewModel CreateSettingsViewModel(
        ShellRole role,
        string displayName,
        string username,
        IReadOnlyList<string> moduleTitles,
        Action? onChangePassword,
        Action? onLogout) =>
        new(
            _userSettingsService,
            role,
            displayName,
            username,
            moduleTitles,
            onChangePassword,
            onLogout,
            _dialogService.ConfirmAction);

    private DashboardViewModel CreateDashboardViewModel(
        IDashboardService dashboardService,
        string currentUserDisplayName) =>
        new(
            dashboardService,
            currentUserDisplayName,
            _dialogService.OpenDashboardPrintPreview,
            _exportService.ExportDashboardToCsv);

    private ExaminationViewModel CreateExaminationViewModel(
        IMedicalRecordService medicalRecordService,
        IPrescriptionService prescriptionService) =>
        new(
            medicalRecordService,
            prescriptionService,
            _dialogService.OpenVisitRecordDetailDialog,
            _dialogService.OpenFollowUpPrintPreview,
            _dialogService.OpenPrescriptionPrintPreview,
            _dialogService.ConfirmAction);

    private BillingViewModel CreateBillingViewModel(
        IBillingService billingService,
        string cashierName) =>
        new(
            billingService,
            cashierName,
            _dialogService.OpenInvoicePrintPreview,
            invoice => _dialogService.OpenProposeDiscountDialog(billingService, invoice),
            _dialogService.ConfirmAction);

    private AppointmentsViewModel CreateAppointmentsViewModel(
        IAppointmentService appointmentService,
        bool canManageAppointments) =>
        new(
            appointmentService,
            canManageAppointments,
            (lookups, suggestedStartTime, preferredDoctorId) =>
                _dialogService.OpenCreateAppointmentDialog(appointmentService, lookups, suggestedStartTime, preferredDoctorId),
            (existing, lookups, suggestedStartTime) =>
                _dialogService.OpenRescheduleAppointmentDialog(appointmentService, existing, lookups, suggestedStartTime),
            existing => _dialogService.OpenCancelAppointmentDialog(appointmentService, existing));

    private PatientsViewModel CreatePatientsViewModel(
        IPatientService patientService,
        IInsuranceLookupService insuranceLookupService,
        bool canManagePatients,
        bool canEditTier,
        bool canViewClinicalDetails,
        string currentUserDisplayName,
        Action<PatientListItem>? bookAppointmentForPatient,
        Func<int, Task>? openClinicalVisitAsync = null) =>
        new(
            patientService,
            insuranceLookupService,
            canManagePatients,
            canEditTier,
            canViewClinicalDetails,
            currentUserDisplayName,
            (existing, lookups) => _dialogService.OpenPatientFormDialog(patientService, lookups, canEditTier, existing, currentUserDisplayName),
            _dialogService.ConfirmAction,
            _dialogService.OpenPatientListPrintPreview,
            _exportService.ExportPatientListToCsv,
            bookAppointmentForPatient,
            openClinicalVisitAsync);

    private SpecialtiesViewModel CreateSpecialtiesViewModel(IClinicCatalogService catalogService) =>
        new(catalogService, _dialogService.ConfirmAction, _exportService.ExportSpecialtiesToCsv);

    private ServicesCatalogViewModel CreateServicesCatalogViewModel(IClinicCatalogService catalogService) =>
        new(
            catalogService,
            (existing, categories) => _dialogService.OpenServiceFormDialog(catalogService, existing, categories),
            _dialogService.ConfirmAction,
            _exportService.ExportServicesToCsv);

    private MedicinesCatalogViewModel CreateMedicinesCatalogViewModel(IClinicCatalogService catalogService) =>
        new(
            catalogService,
            (existing, units) => _dialogService.OpenMedicineFormDialog(catalogService, existing, units),
            medicine => _dialogService.OpenStockInDialog(catalogService, medicine),
            _dialogService.ConfirmAction,
            _exportService.ExportMedicinesToCsv);

    private StaffManagementViewModel CreateStaffManagementViewModel(IStaffManagementService staffService) =>
        new(
            staffService,
            existing => _dialogService.OpenDoctorFormDialog(staffService, existing),
            existing => _dialogService.OpenStaffMemberFormDialog(staffService, existing),
            (isDoctor, targetId, code, fullName, requiredRole, currentAccountId, currentUsername) =>
                _dialogService.OpenLinkAccountDialog(staffService, isDoctor, targetId, code, fullName, requiredRole, currentAccountId, currentUsername),
            _dialogService.ConfirmAction,
            _exportService.ExportDoctorsToCsv,
            _exportService.ExportStaffMembersToCsv);

    private AdminShiftsViewModel CreateAdminShiftsViewModel(
        IWorkScheduleService scheduleService,
        string approverName) =>
        new(
            scheduleService,
            approverName,
            defaultDate => _dialogService.OpenAssignShiftDialog(scheduleService, approverName, defaultDate),
            _dialogService.ConfirmAction,
            _exportService.ExportWeeklyScheduleToCsv);

    private DoctorScheduleViewModel CreateDoctorScheduleViewModel(
        IWorkScheduleService scheduleService,
        Action navigateToAppointments) =>
        new(scheduleService, navigateToAppointments);

    private DoctorAvailabilityViewModel CreateDoctorAvailabilityViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName) =>
        new(scheduleService, doctorId, doctorDisplayName, _dialogService.ConfirmAction);

    private DoctorMyShiftsViewModel CreateDoctorMyShiftsViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName) =>
        new(
            scheduleService,
            doctorId,
            doctorDisplayName,
            shift => _dialogService.OpenShiftChangeRequestDialog(scheduleService, shift),
            _exportService.ExportDoctorMonthShiftsToIcs,
            _exportService.OpenExternalUrl);

    private DiscountApprovalsViewModel CreateDiscountApprovalsViewModel(
        IFinanceService financeService,
        string reviewerName) =>
        new(
            financeService,
            reviewerName,
            _dialogService.OpenRejectDiscountDialog,
            _dialogService.ConfirmAction,
            _exportService.ExportDiscountsToCsv);

    private DoctorIncomeReportViewModel CreateDoctorIncomeReportViewModel(
        IFinanceService financeService,
        string preparedBy) =>
        new(
            financeService,
            preparedBy,
            _dialogService.OpenDoctorIncomePrintPreview,
            _exportService.ExportDoctorIncomeToCsv);
}
