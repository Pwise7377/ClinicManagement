using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Authentication;

public sealed record UserSession(
    int AccountId,
    string Username,
    string FullName,
    string Role,
    ShellRole ShellRole,
    int? DoctorId);
