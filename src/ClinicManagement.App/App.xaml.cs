using System.Windows;
using ClinicManagement.App.Data;
using ClinicManagement.App.Services.Appointments;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.ViewModels;
using ClinicManagement.App.ViewModels.Admin;
using ClinicManagement.App.ViewModels.Appointments;
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.ViewModels.Billing;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.Views.Admin;
using ClinicManagement.App.Views.Appointments;
using ClinicManagement.App.Views.Authentication;
using ClinicManagement.App.Views.Billing;
using ClinicManagement.App.Views.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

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
    private readonly IAppointmentService _appointmentService;
    private readonly IBillingService _billingService;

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
        _appointmentService = new InMemoryAppointmentService(_authorizationService);
        _billingService = new InMemoryBillingService(_authorizationService);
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
        foreach (var argument in args)
        {
            ShellRole? role = argument switch
            {
                "--preview=Admin" => ShellRole.Admin,
                "--preview=Doctor" => ShellRole.Doctor,
                "--preview=Receptionist" => ShellRole.Receptionist,
                _ => null
            };
            if (role.HasValue)
            {
                var previewPatientService = new InMemoryPatientService(authorizationService: null);
                var previewAppointmentService = new InMemoryAppointmentService(authorizationService: null);
                var previewBillingService = new InMemoryBillingService(authorizationService: null);
                return new MainWindow(new MainViewModel(
                    role,
                    "Tài khoản xem thử",
                    item => item.Id switch
                    {
                        "patients" => CreatePatientsViewModel(
                            previewPatientService,
                            canManagePatients: role.Value is ShellRole.Admin or ShellRole.Receptionist,
                            canEditTier: role.Value == ShellRole.Admin),
                        "appointments" => CreateAppointmentsViewModel(
                            previewAppointmentService,
                            canManageAppointments: role.Value is ShellRole.Admin or ShellRole.Receptionist),
                        "invoices" => CreateBillingViewModel(
                            previewBillingService,
                            "Tài khoản xem thử"),
                        _ => item
                    }));
            }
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

        var shellWindow = new MainWindow(shellViewModel);
        MainWindow = shellWindow;
        shellWindow.Show();
        previousWindow?.Close();
    }

    private void HandleLogout()
    {
        var previousWindow = MainWindow;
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
            return CreatePatientsViewModel(
                _patientService,
                canManagePatients: _authorizationService.HasPermission(ClinicPermission.ManagePatients),
                canEditTier: _authorizationService.HasPermission(ClinicPermission.ManagePatientTiers));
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
            (existing, lookups, suggestedStartTime) => OpenRescheduleAppointmentDialog(appointmentService, existing, lookups, suggestedStartTime),
            existing => OpenCancelAppointmentDialog(appointmentService, existing));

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
        bool canManagePatients,
        bool canEditTier) =>
        new(
            patientService,
            canManagePatients,
            (existing, lookups) => OpenPatientFormDialog(patientService, lookups, canEditTier, existing),
            ConfirmAction);

    private string? OpenPatientFormDialog(
        IPatientService patientService,
        PatientLookups lookups,
        bool canEditTier,
        PatientListItem? existing)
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
        });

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
