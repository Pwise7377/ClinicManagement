using System.IO;
using System.Text;
using System.Windows;
using ClinicManagement.App.Data;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Dashboard;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;
using ClinicManagement.App.ViewModels;
using ClinicManagement.App.ViewModels.Admin;
using ClinicManagement.App.ViewModels.Appointments;
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.ViewModels.Billing;
using ClinicManagement.App.ViewModels.Dashboard;
using ClinicManagement.App.ViewModels.MedicalRecords;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.Views.Admin;
using ClinicManagement.App.Views.Appointments;
using ClinicManagement.App.Views.Authentication;
using ClinicManagement.App.Views.Billing;
using ClinicManagement.App.Views.Dashboard;
using ClinicManagement.App.Views.MedicalRecords;
using ClinicManagement.App.Views.Patients;
using ClinicManagement.App.Views.Prescriptions;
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
        _patientService = new InMemoryPatientService(_authorizationService);
        _insuranceLookupService = new MockInsuranceLookupService();
        _appointmentService = new InMemoryAppointmentService(_authorizationService);
        _billingService = new InMemoryBillingService(_authorizationService);
        _medicalRecordService = new SmartMedicalRecordService(
            new EfCoreMedicalRecordService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryMedicalRecordService(_sessionContext, _authorizationService));
        _prescriptionService = new SmartPrescriptionService(
            new EfCorePrescriptionService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryPrescriptionService(_authorizationService));
        _dashboardService = new SmartDashboardService(
            new EfCoreDashboardService(CreateDbContext, _authorizationService),
            new InMemoryDashboardService(_authorizationService));
    }

    internal ISessionContext SessionContext => _sessionContext;
    internal IAuthorizationService AuthorizationService => _authorizationService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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
            var previewBillingService = new InMemoryBillingService(authorizationService: null);
            var previewMedicalRecordService = new InMemoryMedicalRecordService(sessionContext: null, authorizationService: null);
            var previewPrescriptionService = new InMemoryPrescriptionService(authorizationService: null);
            var previewDashboardService = new InMemoryDashboardService(authorizationService: null);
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
                    _ => item
                });

            _activeShellViewModel = previewShell;
            if (!string.IsNullOrWhiteSpace(initialModuleId))
            {
                NavigateToModule(previewShell, initialModuleId);
            }

            return new MainWindow(previewShell);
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
            HandleChangePassword);

        _activeShellViewModel = shellViewModel;
        var shellWindow = new MainWindow(shellViewModel);
        MainWindow = shellWindow;
        shellWindow.Show();
        previousWindow?.Close();
    }

    private void HandleLogout()
    {
        var previousWindow = MainWindow;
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

        return item;
    }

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
