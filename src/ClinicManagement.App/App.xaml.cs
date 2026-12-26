using System.Windows;
using ClinicManagement.App.Data;
using ClinicManagement.App.Navigation;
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
using ClinicManagement.App.ViewModels.Authentication;
using ClinicManagement.App.Views.Authentication;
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
    private readonly INotificationService _notificationService;
    private readonly JsonUserSettingsService _userSettingsService;
    private readonly ClinicDialogService _dialogService;
    private readonly ClinicExportService _exportService;
    private readonly ShellModuleFactory _moduleFactory;
    private MainViewModel? _activeShellViewModel;

    public App()
    {
        _sessionContext = new SessionContext();
        _passwordHasher = new Pbkdf2PasswordHasher();
        _accountSeeder = new StaffProfileSeeder(new AccountSeeder(CreateDbContext, _passwordHasher), CreateDbContext);
        _authorizationService = new AuthorizationService(_sessionContext);
        _authService = new AuthService(CreateDbContext, _passwordHasher, _sessionContext, _accountSeeder);
        _notificationService = new JsonNotificationService();
        _userSettingsService = new JsonUserSettingsService();
        _userSettingsService.SettingsChanged += HandleUserSettingsChanged;

        var accountManagementService = new AccountManagementService(
            CreateDbContext,
            _passwordHasher,
            _sessionContext,
            _authorizationService);
        var patientService = new EfCorePatientService(CreateDbContext, _authorizationService);
        var insuranceLookupService = new MockInsuranceLookupService();
        var appointmentService = new EfCoreAppointmentService(CreateDbContext, _authorizationService, _sessionContext);
        var billingService = new InMemoryBillingService(_authorizationService, _notificationService);
        var medicalRecordService = new SmartMedicalRecordService(
            new EfCoreMedicalRecordService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryMedicalRecordService(_sessionContext, _authorizationService));
        var prescriptionService = new SmartPrescriptionService(
            new EfCorePrescriptionService(CreateDbContext, _sessionContext, _authorizationService),
            new InMemoryPrescriptionService(_authorizationService));
        var dashboardService = new SmartDashboardService(
            new EfCoreDashboardService(CreateDbContext, _authorizationService),
            new InMemoryDashboardService(_authorizationService));
        var catalogService = new EfCoreClinicCatalogService(CreateDbContext, _authorizationService);
        var staffService = new EfCoreStaffManagementService(CreateDbContext, _authorizationService, _sessionContext);
        var workScheduleService = new EfCoreWorkScheduleService(CreateDbContext, _authorizationService, _sessionContext, _notificationService);
        var financeService = new InMemoryFinanceService(_authorizationService, _notificationService);

        _dialogService = new ClinicDialogService(() => MainWindow, _sessionContext);
        _exportService = new ClinicExportService(() => MainWindow);
        _moduleFactory = new ShellModuleFactory(
            _sessionContext,
            _authorizationService,
            accountManagementService,
            patientService,
            insuranceLookupService,
            appointmentService,
            billingService,
            medicalRecordService,
            prescriptionService,
            dashboardService,
            catalogService,
            staffService,
            workScheduleService,
            financeService,
            _notificationService,
            _userSettingsService,
            _dialogService,
            _exportService);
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
            var previewShell = _moduleFactory.CreatePreviewShell(previewRole.Value, initialModuleId);
            _activeShellViewModel = previewShell;

            var previewWindow = new MainWindow(previewShell);
            previewWindow.ApplyPreferences(_userSettingsService, _userSettingsService.Current);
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
            item => _moduleFactory.ResolveAuthorizedModule(
                item,
                () => _activeShellViewModel,
                HandleChangePassword,
                HandleLogout),
            HandleLogout,
            HandleChangePassword,
            _notificationService,
            session.DoctorId,
            HandleToggleThemeMode);

        _activeShellViewModel?.DetachNotifications();
        _activeShellViewModel = shellViewModel;

        var shellWindow = new MainWindow(shellViewModel);
        shellWindow.ApplyPreferences(_userSettingsService, _userSettingsService.Current);
        MainWindow = shellWindow;
        shellWindow.Show();
        previousWindow?.Close();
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

    private void HandleChangePassword() => _dialogService.OpenChangePasswordDialog(_authService);

    private void HandleToggleThemeMode()
    {
        var current = _userSettingsService.Current;
        var nextMode = current.IsDarkMode ? ThemeModes.Light : ThemeModes.Dark;
        _userSettingsService.Save(current with { ThemeMode = nextMode });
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
