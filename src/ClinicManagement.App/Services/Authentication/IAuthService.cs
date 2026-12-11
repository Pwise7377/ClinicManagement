using System.Security;

namespace ClinicManagement.App.Services.Authentication;

public interface IAuthService
{
    Task<AuthResult> AuthenticateAsync(string username, SecureString password, CancellationToken cancellationToken = default);
    Task<OperationResult> ChangePasswordAsync(
        SecureString currentPassword,
        SecureString newPassword,
        SecureString confirmPassword,
        CancellationToken cancellationToken = default);
    void Logout();
}
