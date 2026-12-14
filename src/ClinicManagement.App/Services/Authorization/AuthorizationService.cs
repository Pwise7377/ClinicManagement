using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.Services.Authorization;

public sealed class AuthorizationService : IAuthorizationService
{
    private static readonly IReadOnlyDictionary<string, HashSet<ClinicPermission>> RolePermissions =
        new Dictionary<string, HashSet<ClinicPermission>>(StringComparer.Ordinal)
        {
            [AccountRoles.Admin] =
            [
                ClinicPermission.ManageAccounts,
                ClinicPermission.ManageStaff,
                ClinicPermission.ManageSpecialties,
                ClinicPermission.ViewSpecialties,
                ClinicPermission.ManageWorkShifts,
                ClinicPermission.ViewWorkShifts,
                ClinicPermission.ManagePatients,
                ClinicPermission.ViewPatientSummary,
                ClinicPermission.ViewClinicalDetails,
                ClinicPermission.ManageAppointments,
                ClinicPermission.ManageInvoices,
                ClinicPermission.ApproveManualDiscount,
                ClinicPermission.ManagePatientTiers,
                ClinicPermission.ViewDoctorIncomeReport,
                ClinicPermission.ManageCatalogAndInventory,
                ClinicPermission.ViewCatalogAndInventory,
                ClinicPermission.ViewDashboard
            ],
            [AccountRoles.Doctor] =
            [
                ClinicPermission.ViewSpecialties,
                ClinicPermission.RegisterAvailability,
                ClinicPermission.ViewWorkShifts,
                ClinicPermission.ViewPatientSummary,
                ClinicPermission.ViewClinicalDetails,
                ClinicPermission.WriteClinicalRecords,
                ClinicPermission.ViewOwnAppointments,
                ClinicPermission.PrescribeMedicine,
                ClinicPermission.ViewCatalogAndInventory
            ],
            [AccountRoles.Receptionist] =
            [
                ClinicPermission.ViewSpecialties,
                ClinicPermission.ViewWorkShifts,
                ClinicPermission.ManagePatients,
                ClinicPermission.ViewPatientSummary,
                ClinicPermission.ManageAppointments,
                ClinicPermission.ManageInvoices,
                ClinicPermission.ViewCatalogAndInventory
            ]
        };

    private static readonly IReadOnlyDictionary<string, HashSet<string>> RoleModules =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            [AccountRoles.Admin] =
            [
                "overview", "shifts", "patients", "staff", "specialties",
                "medicines", "services", "discounts", "income", "accounts", "settings"
            ],
            [AccountRoles.Receptionist] =
            [
                "appointments", "patients", "invoices", "doctor-schedule", "settings"
            ],
            [AccountRoles.Doctor] =
            [
                "examination", "availability", "my-shifts", "settings"
            ]
        };

    private readonly ISessionContext _sessionContext;

    public AuthorizationService(ISessionContext sessionContext)
    {
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
    }

    public bool HasPermission(ClinicPermission permission)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null || !AccountRoles.IsKnownRole(session.Role))
        {
            return false;
        }

        return RolePermissions.TryGetValue(session.Role, out var permissions)
            && permissions.Contains(permission);
    }

    public void EnsureAuthorized(ClinicPermission permission)
    {
        if (!_sessionContext.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");
        }

        if (!HasPermission(permission))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền thực hiện thao tác này.");
        }
    }

    public bool IsInRole(params string[] allowedRoles)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null || !AccountRoles.IsKnownRole(session.Role) || allowedRoles is null || allowedRoles.Length == 0)
        {
            return false;
        }

        return allowedRoles.Any(role => string.Equals(role, session.Role, StringComparison.Ordinal));
    }

    public void EnsureRole(params string[] allowedRoles)
    {
        if (!_sessionContext.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");
        }

        if (!IsInRole(allowedRoles))
        {
            throw new UnauthorizedAccessException("Vai trò hiện tại không có quyền thực hiện thao tác này.");
        }
    }

    public bool CanAccessClinicalDetails() => HasPermission(ClinicPermission.ViewClinicalDetails);

    public bool CanAccessModule(string moduleId)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null || string.IsNullOrWhiteSpace(moduleId) || !AccountRoles.IsKnownRole(session.Role))
        {
            return false;
        }

        return RoleModules.TryGetValue(session.Role, out var modules)
            && modules.Contains(moduleId);
    }
}
