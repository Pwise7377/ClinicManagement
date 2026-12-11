namespace ClinicManagement.App.Services.Authorization;

public interface IAuthorizationService
{
    bool HasPermission(ClinicPermission permission);
    void EnsureAuthorized(ClinicPermission permission);
    bool IsInRole(params string[] allowedRoles);
    void EnsureRole(params string[] allowedRoles);
    bool CanAccessClinicalDetails();
    bool CanAccessModule(string moduleId);
}
