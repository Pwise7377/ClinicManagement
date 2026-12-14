using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using ClinicManagement.App.Data;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Catalogs;
using ClinicManagement.App.Services.Dashboard;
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
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.ViewModels.Billing;
using ClinicManagement.App.ViewModels.Catalogs;
using ClinicManagement.App.ViewModels.Dashboard;
using ClinicManagement.App.ViewModels.Finance;
using ClinicManagement.App.ViewModels.MedicalRecords;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.ViewModels.Schedules;
using ClinicManagement.App.ViewModels.Settings;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Win32;

namespace ClinicManagement.App;

public partial class App : Application
{
    private readonly ISessionContext _sessionContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAccountSeeder _accountSeeder;
    private readonly IAuthService _authService;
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
    private readonly JsonUserSettingsService _userSettingsService;
    private MainViewModel? _activeShellViewModel;

    public App()
    {
        _sessionContext = new SessionContext();
        _passwordHasher = new Pbkdf2PasswordHasher();
        _accountSeeder = new AccountSeeder(CreateDbContext, _passwordHasher);
        _authorizationService = new AuthorizationService(_sessionContext);
        _authService = new AuthService(CreateDbContext, _passwordHasher, _sessionContext, _accountSeeder);
        _accountManagementService = new AccountManagementService(
            CreateDbContext,
            _passwordHasher,
            _sessionContext,
            _authorizationService);
        _notificationService = new JsonNotificationService();
        _patientService = new InMemoryPatientService(_authorizationService);
        _insuranceLookupService = new MockInsuranceLookupService();
        _appointmentService = new InMemoryAppointmentService(_authorizationService);
        _billingService = new InMemoryBillingService(_authorizationService, _notificationService);
        _medicalRecordService = new SmartMedicalRecordService(
            new EfCoreMedicalRecordService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryMedicalRecordService(_sessionContext, _authorizationService));
        _prescriptionService = new SmartPrescriptionService(
            new EfCorePrescriptionService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryPrescriptionService(_authorizationService));
        _dashboardService = new SmartDashboardService(
            new EfCoreDashboardService(CreateDbContext, _authorizationService),
            new InMemoryDashboardService(_authorizationService));
        _catalogService = new InMemoryClinicCatalogService(_authorizationService);
        _staffService = new InMemoryStaffManagementService(_authorizationService);
        _workScheduleService = new InMemoryWorkScheduleService(_sessionContext, _authorizationService, _notificationService);
        _financeService = new InMemoryFinanceService(_authorizationService, _notificationService);
        _userSettingsService = new JsonUserSettingsService();
        _userSettingsService.SettingsChanged += HandleUserSettingsChanged;
    }

    internal ISessionContext SessionContext => _sessionContext;
    internal IAuthorizationService AuthorizationService => _authorizationService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _userSettingsService.ApplyThemeResources(Resources, windowResources: null, _userSettingsService.Current);
        var startupWindow = CreateStartupWindow(e.Args);
        MainWindow = startupWindow;
        MainWindow.Show();

        if (startupWindow is LoginWindow)
        {
            _ = _accountSeeder.EnsureSeededAsync();
        }
    }

    private Window CreateStartupWindow(string[] args)
    {
#if DEBUG
        ShellRole? previewRole = null;
        string? initialModuleId = null;

        foreach (var argument in args)
        {
            if (argument.StartsWith("--module=", StringComparison.OrdinalIgnoreCase))
            {
                initialModuleId = argument["--module=".Length..].Trim();
                continue;
            }

            previewRole ??= argument switch
            {
                "--preview=Admin" => ShellRole.Admin,
                "--preview=Doctor" => ShellRole.Doctor,
                "--preview=Receptionist" => ShellRole.Receptionist,
                _ => null
            };
        }

        if (previewRole.HasValue)
        {
            var role = previewRole.Value;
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
                            ? visitId => OpenClinicalVisitDetailAsync(previewMedicalRecordService, visitId)
                            : null),
                    "appointments" => CreateAppointmentsViewModel(
                        previewAppointmentService,
                        canManageAppointments: role is ShellRole.Admin or ShellRole.Receptionist),
                    "invoices" => CreateBillingViewModel(
                        previewBillingService,
                        previewUserName),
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
                doctorId: role == ShellRole.Doctor ? 1 : null);

            _activeShellViewModel = previewShell;
            var previewWindow = new MainWindow(previewShell);
            previewWindow.ApplyPreferences(_userSettingsService, _userSettingsService.Current);
            if (!string.IsNullOrWhiteSpace(initialModuleId))
            {
                if (string.Equals(initialModuleId, "settings", StringComparison.OrdinalIgnoreCase))
                {
                    previewShell.OpenSettings();
                }
                else
                {
                    NavigateToModule(previewShell, initialModuleId);
                }
            }

            return previewWindow;
        }
#endif
        return CreateLoginWindow();
    }

    private LoginWindow CreateLoginWindow()
    {
        var loginViewModel = new LoginViewModel(_authService, HandleAuthenticated);
        return new LoginWindow(loginViewModel);
    }

    private void HandleAuthenticated(UserSession session)
    {
        var previousWindow = MainWindow;
        var shellViewModel = new MainViewModel(
            session.ShellRole,
            session.FullName,
            ResolveAuthorizedModule,
            HandleLogout,
            HandleChangePassword,
            _notificationService,
            session.DoctorId);

        _activeShellViewModel?.DetachNotifications();
        _activeShellViewModel = shellViewModel;
        var shellWindow = new MainWindow(shellViewModel);
        shellWindow.ApplyPreferences(_userSettingsService, _userSettingsService.Current);
        MainWindow = shellWindow;
        shellWindow.Show();
        previousWindow?.Close();
    }

    private void HandleUserSettingsChanged(object? sender, UserPreferences preferences)
    {
        if (MainWindow is MainWindow shellWindow)
        {
            shellWindow.ApplyPreferences(_userSettingsService, preferences);
        }
        else
        {
            _userSettingsService.ApplyThemeResources(Resources, windowResources: null, preferences);
        }
    }

    private void HandleLogout()
    {
        var previousWindow = MainWindow;
        _activeShellViewModel?.DetachNotifications();
        _activeShellViewModel = null;
        _authService.Logout();

        var loginWindow = CreateLoginWindow();
        MainWindow = loginWindow;
        loginWindow.Show();
        previousWindow?.Close();
    }

    private void HandleChangePassword()
    {
        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return;
        }

        string? successMessage = null;
        ChangePasswordDialog? dialog = null;
        var viewModel = new ChangePasswordViewModel(_authService, session.Username, message =>
        {
            successMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new ChangePasswordDialog(viewModel)
        {
            Owner = MainWindow
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(successMessage))
        {
            MessageBox.Show(
                MainWindow,
                successMessage,
                "Đổi mật khẩu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private object ResolveAuthorizedModule(NavigationItem item)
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
                () => NavigateToModule(_activeShellViewModel, "appointments"));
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
                OpenCreateAccountDialog,
                ConfirmAction);
        }

        if (string.Equals(item.Id, "patients", StringComparison.Ordinal))
        {
            _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
            var currentUserName = _sessionContext.CurrentSession?.FullName ?? "Nhân viên tiếp đón";
            var canNavigateAppointments = _activeShellViewModel?.NavigationItems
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
                    ? _ => NavigateToModule(_activeShellViewModel, "appointments")
                    : null,
                openClinicalVisitAsync: canViewClinicalDetails
                    ? visitId => OpenClinicalVisitDetailAsync(_medicalRecordService, visitId)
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
            var moduleTitles = _activeShellViewModel?.NavigationItems.Select(n => n.Title).ToList() ?? [];
            return CreateSettingsViewModel(
                session.ShellRole,
                session.FullName,
                session.Username,
                moduleTitles,
                HandleChangePassword,
                HandleLogout);
        }

        return item;
    }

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
            ConfirmAction);

    private DashboardViewModel CreateDashboardViewModel(
        IDashboardService dashboardService,
        string currentUserDisplayName) =>
        new(
            dashboardService,
            currentUserDisplayName,
            OpenDashboardPrintPreview,
            ExportDashboardToCsv);

    private void OpenDashboardPrintPreview(DashboardSnapshot snapshot, string preparedBy)
    {
        var dialog = new DashboardPrintPreviewDialog(snapshot, preparedBy)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private string? ExportDashboardToCsv(DashboardSnapshot snapshot)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất báo cáo tổng quan phòng khám",
            Filter = "Excel CSV (*.csv)|*.csv",
            FileName = $"BaoCaoTongQuan_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            DefaultExt = ".csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var sb = new StringBuilder();
        sb.AppendLine("BÁO CÁO TỔNG QUAN HOẠT ĐỘNG PHÒNG KHÁM MEDCLINIC");
        sb.AppendLine($"Kỳ thống kê,{EscapeCsv(snapshot.PeriodDisplayLabel)}");
        sb.AppendLine($"Xuất lúc,{snapshot.GeneratedAt:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine();

        sb.AppendLine("CHỈ SỐ TỔNG QUAN");
        sb.AppendLine("Lượt khám hôm nay,Hoàn tất hôm nay,Đang khám/chờ,Doanh thu hôm nay (VNĐ),Lịch hẹn sắp tới,Tổng doanh thu kỳ (VNĐ),Tổng lượt khám kỳ");
        var k = snapshot.Kpis;
        sb.AppendLine($"{k.TodayVisitsTotal},{k.TodayVisitsCompleted},{k.TodayVisitsInProgress},{k.TodayRevenue:0},{k.UpcomingAppointmentsCount},{k.PeriodTotalRevenue:0},{k.PeriodTotalVisits}");
        sb.AppendLine();

        sb.AppendLine("XU HƯỚNG DOANH THU & LƯỢT KHÁM");
        sb.AppendLine("Mốc thời gian,Số lượt khám,Doanh thu (VNĐ)");
        foreach (var t in snapshot.TrendPoints)
        {
            sb.AppendLine($"{EscapeCsv(t.FullPeriodLabel)},{t.VisitCount},{t.Revenue:0}");
        }
        sb.AppendLine();

        sb.AppendLine("THỐNG KÊ THEO CHUYÊN KHOA");
        sb.AppendLine("Chuyên khoa,Số lượt khám,Tỷ trọng (%),Doanh thu (VNĐ)");
        foreach (var s in snapshot.SpecialtyStats)
        {
            sb.AppendLine($"{EscapeCsv(s.SpecialtyName)},{s.VisitCount},{s.SharePercent:0.0},{s.Revenue:0}");
        }
        sb.AppendLine();

        sb.AppendLine("THỐNG KÊ THEO BÁC SĨ");
        sb.AppendLine("Bác sĩ,Chuyên khoa,Số lượt khám,Tỷ lệ hoàn thành (%),Doanh thu (VNĐ),Trạng thái ca");
        foreach (var d in snapshot.DoctorStats)
        {
            var rate = d.TotalScheduledAppointments > 0 ? (double)d.CompletedAppointments / d.TotalScheduledAppointments * 100.0 : 100.0;
            sb.AppendLine($"{EscapeCsv(d.DoctorName)},{EscapeCsv(d.SpecialtyName)},{d.VisitCount},{rate:0},{d.Revenue:0},{EscapeCsv(d.ShiftStatus)}");
        }
        sb.AppendLine();

        sb.AppendLine("TOP THUỐC KÊ NHIỀU NHẤT");
        sb.AppendLine("Hạng,Tên thuốc,Hoạt chất,Đơn vị,Số lượng kê,Số đơn,Thành tiền (VNĐ),Tồn kho hiện tại");
        foreach (var m in snapshot.TopMedicines)
        {
            sb.AppendLine($"{m.Rank},{EscapeCsv(m.MedicineName)},{EscapeCsv(m.ActiveIngredient)},{EscapeCsv(m.Unit)},{m.TotalQuantityPrescribed},{m.PrescriptionCount},{m.TotalRevenue:0},{m.CurrentStock}");
        }

        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return $"Đã xuất báo cáo tổng quan ra file \"{Path.GetFileName(dialog.FileName)}\".";
    }

    private ExaminationViewModel CreateExaminationViewModel(
        IMedicalRecordService medicalRecordService,
        IPrescriptionService prescriptionService) =>
        new(
            medicalRecordService,
            prescriptionService,
            OpenVisitRecordDetailDialog,
            OpenFollowUpPrintPreview,
            OpenPrescriptionPrintPreview,
            ConfirmAction);

    private void OpenPrescriptionPrintPreview(
        ExaminationSessionDetail session,
        int? prescriptionId,
        string diagnosis,
        string doctorNote,
        DateOnly? followUpDate,
        IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine> lines)
    {
        var dialog = new PrescriptionPrintPreviewDialog(
            session,
            prescriptionId,
            diagnosis,
            doctorNote,
            followUpDate,
            lines)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private void OpenVisitRecordDetailDialog(VisitRecordDetail visit)
    {
        var dialog = new VisitRecordDetailDialog(visit)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private void OpenFollowUpPrintPreview(
        ExaminationSessionDetail session,
        string diagnosis,
        string note,
        DateOnly followUpDate)
    {
        var dialog = new FollowUpPrintPreviewDialog(session, diagnosis, note, followUpDate)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private async Task OpenClinicalVisitDetailAsync(IMedicalRecordService medicalRecordService, int visitId)
    {
        var visit = await medicalRecordService.GetVisitDetailAsync(visitId);
        if (visit is null)
        {
            MessageBox.Show(
                MainWindow,
                $"Chưa có chi tiết hồ sơ bệnh án lâm sàng cho lượt khám #{visitId}.",
                "Chi tiết hồ sơ bệnh án",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenVisitRecordDetailDialog(visit);
    }

    private BillingViewModel CreateBillingViewModel(
        IBillingService billingService,
        string cashierName) =>
        new(
            billingService,
            cashierName,
            OpenInvoicePrintPreview,
            invoice => OpenProposeDiscountDialog(billingService, invoice),
            ConfirmAction);

    private void OpenInvoicePrintPreview(InvoiceDetail invoice)
    {
        var dialog = new InvoicePrintPreviewDialog(invoice)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private string? OpenProposeDiscountDialog(
        IBillingService billingService,
        InvoiceDetail invoice)
    {
        string? message = null;
        ProposeDiscountDialog? dialog = null;
        var viewModel = new ProposeDiscountViewModel(
            billingService,
            invoice,
            resultMessage =>
            {
                message = resultMessage;
                if (dialog is not null)
                {
                    dialog.DialogResult = true;
                }
            });

        dialog = new ProposeDiscountDialog(viewModel)
        {
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    private AppointmentsViewModel CreateAppointmentsViewModel(
        IAppointmentService appointmentService,
        bool canManageAppointments) =>
        new(
            appointmentService,
            canManageAppointments,
            (lookups, suggestedStartTime, preferredDoctorId) => OpenCreateAppointmentDialog(appointmentService, lookups, suggestedStartTime, preferredDoctorId),
            (existing, lookups, suggestedStartTime) => OpenRescheduleAppointmentDialog(appointmentService, existing, lookups, suggestedStartTime),
            existing => OpenCancelAppointmentDialog(appointmentService, existing));

    private string? OpenCreateAppointmentDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    private string? OpenRescheduleAppointmentDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? message : null;
    }

    private string? OpenCancelAppointmentDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? message : null;
    }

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
            (existing, lookups) => OpenPatientFormDialog(patientService, lookups, canEditTier, existing, currentUserDisplayName),
            ConfirmAction,
            OpenPatientListPrintPreview,
            ExportPatientListToCsv,
            bookAppointmentForPatient,
            openClinicalVisitAsync);

    private static void NavigateToModule(MainViewModel? shellViewModel, string moduleId)
    {
        if (shellViewModel is null)
        {
            return;
        }

        var target = shellViewModel.NavigationItems.FirstOrDefault(
            nav => string.Equals(nav.Id, moduleId, StringComparison.OrdinalIgnoreCase));
        if (target is not null)
        {
            shellViewModel.SelectedItem = target;
        }
    }

    private void OpenPatientListPrintPreview(IReadOnlyList<PatientListItem> patients, string filterDescription)
    {
        var dialog = new PatientListPrintPreviewDialog(patients, filterDescription)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private string? ExportPatientListToCsv(IReadOnlyList<PatientListItem> patients)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh sách bệnh nhân",
            Filter = "Excel CSV (*.csv)|*.csv",
            FileName = $"DanhSachBenhNhan_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            DefaultExt = ".csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("MaBN,HoVaTen,NgaySinh,GioiTinh,SoDienThoai,DiaChi,HangKhachHang,PhanLoai,SoLuotKham,MaTheBHYT,HanBHYT,KhamGanNhat,NgayTaiKham");

        foreach (var p in patients)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(p.PatientCode),
                EscapeCsv(p.FullName),
                EscapeCsv(p.DateOfBirth.ToString("dd/MM/yyyy")),
                EscapeCsv(p.Gender),
                EscapeCsv(p.Phone),
                EscapeCsv(p.Address),
                EscapeCsv(p.TierName),
                EscapeCsv(p.IsReturningPatient ? "Bệnh nhân cũ" : "Bệnh nhân mới"),
                p.VisitCount.ToString(),
                EscapeCsv(p.InsuranceCardNumber ?? string.Empty),
                EscapeCsv(p.InsuranceExpiryDate?.ToString("dd/MM/yyyy") ?? string.Empty),
                EscapeCsv(p.LastVisitDate?.ToString("dd/MM/yyyy") ?? string.Empty),
                EscapeCsv(p.NextFollowUpDate?.ToString("dd/MM/yyyy") ?? string.Empty)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return $"Đã xuất {patients.Count} hồ sơ bệnh nhân ra file \"{Path.GetFileName(dialog.FileName)}\".";
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }

    private string? OpenPatientFormDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? savedMessage : null;
    }

    private string? OpenCreateAccountDialog()
    {
        string? createdMessage = null;
        CreateAccountDialog? dialog = null;
        var viewModel = new CreateAccountViewModel(_accountManagementService, message =>
        {
            createdMessage = message;
            if (dialog is not null)
            {
                dialog.DialogResult = true;
            }
        });

        dialog = new CreateAccountDialog(viewModel)
        {
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? createdMessage : null;
    }

    private bool ConfirmAction(string title, string message) =>
        MessageBox.Show(
            MainWindow,
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    private SpecialtiesViewModel CreateSpecialtiesViewModel(IClinicCatalogService catalogService) =>
        new(catalogService, ConfirmAction, ExportSpecialtiesToCsv);

    private ServicesCatalogViewModel CreateServicesCatalogViewModel(IClinicCatalogService catalogService) =>
        new(
            catalogService,
            (existing, categories) => OpenServiceFormDialog(catalogService, existing, categories),
            ConfirmAction,
            ExportServicesToCsv);

    private MedicinesCatalogViewModel CreateMedicinesCatalogViewModel(IClinicCatalogService catalogService) =>
        new(
            catalogService,
            (existing, units) => OpenMedicineFormDialog(catalogService, existing, units),
            medicine => OpenStockInDialog(catalogService, medicine),
            ConfirmAction,
            ExportMedicinesToCsv);

    private (ClinicServiceItem? Saved, string? Message) OpenServiceFormDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    private (MedicineInventoryItem? Saved, string? Message) OpenMedicineFormDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    private (MedicineInventoryItem? Saved, string? Message) OpenStockInDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    private string? ExportSpecialtiesToCsv(IReadOnlyList<SpecialtyItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh mục chuyên khoa",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_ChuyenKhoa_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã CK,Tên chuyên khoa,Phí khám (VNĐ),Bác sĩ phụ trách,Số bác sĩ,Số lượt khám,Trạng thái,Mô tả");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Name),
                item.ConsultationFee.ToString("0"),
                EscapeCsv(item.LeadDoctorName),
                item.DoctorCount.ToString(),
                item.VisitCount.ToString(),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.Description)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private string? ExportServicesToCsv(IReadOnlyList<ClinicServiceItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh mục dịch vụ kỹ thuật",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_DichVu_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã DV,Phân loại,Tên dịch vụ,Đơn giá (VNĐ),BHYT,Lượt dùng,Trạng thái,Mô tả");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Category),
                EscapeCsv(item.Name),
                item.Price.ToString("0"),
                EscapeCsv(item.InsuranceDisplay),
                item.UsageCount.ToString(),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.Description)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private string? ExportMedicinesToCsv(IReadOnlyList<MedicineInventoryItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh mục thuốc & tồn kho",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_ThuocTonKho_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã thuốc,Tên thuốc,Hoạt chất,ĐVT,Đơn giá (VNĐ),Tồn kho,Ngưỡng cảnh báo,Tình trạng kho,Giá trị tồn (VNĐ),BHYT,Trạng thái");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Name),
                EscapeCsv(item.ActiveIngredient),
                EscapeCsv(item.Unit),
                item.Price.ToString("0"),
                item.StockQuantity.ToString(),
                item.LowStockThreshold.ToString(),
                EscapeCsv(item.StockStatusDisplay),
                item.InventoryValue.ToString("0"),
                EscapeCsv(item.InsuranceDisplay),
                EscapeCsv(item.StatusDisplay)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private StaffManagementViewModel CreateStaffManagementViewModel(IStaffManagementService staffService) =>
        new(
            staffService,
            existing => OpenDoctorFormDialog(staffService, existing),
            existing => OpenStaffMemberFormDialog(staffService, existing),
            (isDoctor, targetId, code, fullName, requiredRole, currentAccountId, currentUsername) =>
                OpenLinkAccountDialog(staffService, isDoctor, targetId, code, fullName, requiredRole, currentAccountId, currentUsername),
            ConfirmAction,
            ExportDoctorsToCsv,
            ExportStaffMembersToCsv);

    private (DoctorListItem? Saved, string? Message) OpenDoctorFormDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    private (StaffMemberListItem? Saved, string? Message) OpenStaffMemberFormDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (saved, savedMessage) : (null, null);
    }

    private (bool Saved, string? Message) OpenLinkAccountDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (true, savedMessage) : (false, null);
    }

    private string? ExportDoctorsToCsv(IReadOnlyList<DoctorListItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh sách bác sĩ chuyên khoa",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_BacSi_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã BS,Họ và tên,SĐT,Chuyên khoa,Lương cứng (VNĐ),Chia doanh thu (%),Tài khoản,Trạng thái,Ngày vào làm");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.FullName),
                EscapeCsv(item.Phone),
                EscapeCsv(item.SpecialtyName),
                item.BaseSalary.ToString("0"),
                item.RevenueShareRate.ToString("0.##"),
                EscapeCsv(item.AccountDisplay),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.JoinedAtDisplay)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private string? ExportStaffMembersToCsv(IReadOnlyList<StaffMemberListItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh sách nhân viên",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_NhanVien_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã NV,Họ và tên,SĐT,Vai trò,Tài khoản,Ghi chú,Trạng thái,Ngày tạo");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.FullName),
                EscapeCsv(item.Phone),
                EscapeCsv(item.RoleDisplay),
                EscapeCsv(item.AccountDisplay),
                EscapeCsv(item.Note),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.CreatedAtDisplay)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private AdminShiftsViewModel CreateAdminShiftsViewModel(
        IWorkScheduleService scheduleService,
        string approverName) =>
        new(
            scheduleService,
            approverName,
            defaultDate => OpenAssignShiftDialog(scheduleService, approverName, defaultDate),
            ConfirmAction,
            ExportWeeklyScheduleToCsv);

    private DoctorScheduleViewModel CreateDoctorScheduleViewModel(
        IWorkScheduleService scheduleService,
        Action navigateToAppointments) =>
        new(scheduleService, navigateToAppointments);

    private DoctorAvailabilityViewModel CreateDoctorAvailabilityViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName) =>
        new(scheduleService, doctorId, doctorDisplayName, ConfirmAction);

    private DoctorMyShiftsViewModel CreateDoctorMyShiftsViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName) =>
        new(
            scheduleService,
            doctorId,
            doctorDisplayName,
            shift => OpenShiftChangeRequestDialog(scheduleService, shift),
            ExportDoctorMonthShiftsToIcs,
            OpenExternalUrl);

    private (WorkShiftItem? Created, string? Message) OpenAssignShiftDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (created, message) : (null, null);
    }

    private (WorkShiftItem? Updated, string? Message) OpenShiftChangeRequestDialog(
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
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? (updated, message) : (null, null);
    }

    private string? ExportWeeklyScheduleToCsv(WeeklyScheduleMatrix matrix)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất lịch ca làm việc tuần",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_LichCaTuan_{matrix.WeekStart:yyyyMMdd}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        static string FormatDayCell(DayScheduleCell cell) =>
            cell.Shifts.Count == 0
                ? string.Empty
                : string.Join(" | ", cell.Shifts.Select(s => $"{s.TimeRangeDisplay} ({s.Status})"));

        var builder = new StringBuilder();
        builder.AppendLine($"Mã BS,Bác sĩ,Chuyên khoa,{string.Join(",", matrix.Headers.Select(h => EscapeCsv($"{h.DayName} ({h.ShortDate})")))}");
        foreach (var row in matrix.Rows)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(row.DoctorCode),
                EscapeCsv(row.DoctorName),
                EscapeCsv(row.SpecialtyName),
                EscapeCsv(FormatDayCell(row.Mon)),
                EscapeCsv(FormatDayCell(row.Tue)),
                EscapeCsv(FormatDayCell(row.Wed)),
                EscapeCsv(FormatDayCell(row.Thu)),
                EscapeCsv(FormatDayCell(row.Fri)),
                EscapeCsv(FormatDayCell(row.Sat)),
                EscapeCsv(FormatDayCell(row.Sun))));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private string? ExportDoctorMonthShiftsToIcs(
        IReadOnlyList<WorkShiftItem> shifts,
        string doctorDisplayName,
        int year,
        int month)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất lịch trực bác sĩ ra Calendar (.ics)",
            Filter = "iCalendar (*.ics)|*.ics",
            DefaultExt = ".ics",
            FileName = $"MedClinic_LichTruc_{year}{month:D2}.ics"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var icsContent = IcsCalendarExportBuilder.BuildIcs(shifts, doctorDisplayName, year, month);
        File.WriteAllText(dialog.FileName, icsContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return Path.GetFileName(dialog.FileName);
    }

    private static void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(url)
        {
            UseShellExecute = true
        });
    }

    private DiscountApprovalsViewModel CreateDiscountApprovalsViewModel(
        IFinanceService financeService,
        string reviewerName) =>
        new(
            financeService,
            reviewerName,
            OpenRejectDiscountDialog,
            ConfirmAction,
            ExportDiscountsToCsv);

    private DoctorIncomeReportViewModel CreateDoctorIncomeReportViewModel(
        IFinanceService financeService,
        string preparedBy) =>
        new(
            financeService,
            preparedBy,
            OpenDoctorIncomePrintPreview,
            ExportDoctorIncomeToCsv);

    private string? OpenRejectDiscountDialog(DiscountApprovalItem item)
    {
        var dialog = new RejectDiscountDialog(item)
        {
            Owner = MainWindow
        };

        return dialog.ShowDialog() == true ? dialog.RejectReason : null;
    }

    private void OpenDoctorIncomePrintPreview(DoctorIncomeReportSnapshot snapshot, string preparedBy)
    {
        var dialog = new DoctorIncomePrintPreviewDialog(snapshot, preparedBy)
        {
            Owner = MainWindow
        };
        dialog.ShowDialog();
    }

    private string? ExportDiscountsToCsv(IReadOnlyList<DiscountApprovalItem> items)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất danh sách đề xuất giảm giá thủ công",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_DuyetGiamGia_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine("Mã HĐ,Mã BN,Bệnh nhân,Hạng,Bác sĩ,Chuyên khoa,Tổng gốc (VNĐ),BHYT (VNĐ),Giảm hạng (VNĐ),Giảm đề xuất (VNĐ),Dự kiến BN trả (VNĐ),Lý do đề xuất,Trạng thái duyệt,Trạng thái HĐ,Người đề xuất,Thời điểm đề xuất,Người duyệt,Thời điểm duyệt,Ghi chú duyệt");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.InvoiceCode),
                EscapeCsv(item.PatientCode),
                EscapeCsv(item.PatientName),
                EscapeCsv(item.PatientTierName),
                EscapeCsv(item.DoctorName),
                EscapeCsv(item.SpecialtyName),
                item.GrossTotal.ToString("0"),
                item.InsuranceAmount.ToString("0"),
                item.TierDiscount.ToString("0"),
                item.ProposedManualDiscount.ToString("0"),
                item.ProjectedPatientPay.ToString("0"),
                EscapeCsv(item.Reason),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.InvoiceStatusDisplay),
                EscapeCsv(item.RequestedByName),
                EscapeCsv(item.RequestedAtDisplay),
                EscapeCsv(item.ReviewedByName ?? string.Empty),
                EscapeCsv(item.ReviewedAtDisplay),
                EscapeCsv(item.ReviewNote ?? string.Empty)));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private string? ExportDoctorIncomeToCsv(DoctorIncomeReportSnapshot snapshot)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất báo cáo thu nhập bác sĩ",
            Filter = "CSV (Excel UTF-8)|*.csv",
            DefaultExt = ".csv",
            FileName = $"MedClinic_BaoCaoThuNhap_{snapshot.Year}{snapshot.Month:D2}.csv"
        };

        if (dialog.ShowDialog(MainWindow) != true)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine($"BÁO CÁO THU NHẬP BÁC SĨ — {snapshot.MonthDisplay}");
        builder.AppendLine($"Tổng bác sĩ,{snapshot.TotalDoctors},Tổng HĐ đã thanh toán,{snapshot.TotalPaidInvoices},Tổng chi trả (VNĐ),{snapshot.GrandTotalIncome:0}");
        builder.AppendLine();
        builder.AppendLine("Mã BS,Bác sĩ,Chuyên khoa,Số HĐ đã TT,Lương cơ bản (VNĐ),Doanh thu chia sẻ (VNĐ),Tỷ lệ chia (%),Hoa hồng (VNĐ),Tổng thu nhập (VNĐ)");
        foreach (var d in snapshot.Doctors)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(d.DoctorCode),
                EscapeCsv(d.DoctorName),
                EscapeCsv(d.SpecialtyName),
                d.PaidInvoiceCount.ToString(),
                d.BaseSalary.ToString("0"),
                d.ShareableRevenue.ToString("0"),
                d.RevenueShareRate.ToString("0.##"),
                d.CommissionAmount.ToString("0"),
                d.TotalIncome.ToString("0")));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Path.GetFileName(dialog.FileName);
    }

    private static ClinicDbContext CreateDbContext()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
            .Build();

        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Thiếu cấu hình chuỗi kết nối cơ sở dữ liệu.");

        var options = new DbContextOptionsBuilder<ClinicDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ClinicDbContext(options);
    }
}
