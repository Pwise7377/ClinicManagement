using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Authentication;

public static class AccountRoles
{
    public const string Admin = "Admin";
    public const string Doctor = "Doctor";
    public const string Receptionist = "Receptionist";

    public static bool IsKnownRole(string? role) => TryParseShellRole(role, out _);

    public static bool TryParseShellRole(string? role, out ShellRole shellRole)
    {
        switch (role)
        {
            case Admin:
                shellRole = ShellRole.Admin;
                return true;
            case Doctor:
                shellRole = ShellRole.Doctor;
                return true;
            case Receptionist:
                shellRole = ShellRole.Receptionist;
                return true;
            default:
                shellRole = default;
                return false;
        }
    }
}
