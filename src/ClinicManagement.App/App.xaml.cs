using System.Windows;
using ClinicManagement.App.Data;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.ViewModels;
using ClinicManagement.App.ViewModels.Admin;
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.ViewModels.Patients;
using ClinicManagement.App.Views.Admin;
using ClinicManagement.App.Views.Authentication;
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
                return new MainWindow(new MainViewModel(
                    role,
                    "Tài khoản xem thử",
                    item => string.Equals(item.Id, "patients", StringComparison.Ordinal)
                        ? CreatePatientsViewModel(
                            previewPatientService,
                            canManagePatients: role.Value is ShellRole.Admin or ShellRole.Receptionist,
                            canEditTier: role.Value == ShellRole.Admin)
                        : item));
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

        return item;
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
