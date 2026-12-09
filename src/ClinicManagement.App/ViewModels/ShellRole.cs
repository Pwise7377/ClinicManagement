namespace ClinicManagement.App.ViewModels;

// Presentation roles only. The authentication layer owns the account and its permissions.
public enum ShellRole
{
    Admin,
    Receptionist,
    Doctor
}
