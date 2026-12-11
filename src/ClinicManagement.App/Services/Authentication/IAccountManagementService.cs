using System.Security;

namespace ClinicManagement.App.Services.Authentication;

public sealed record AccountSummary(
    int AccountId,
    string Username,
    string FullName,
    string Phone,
    string Role,
    bool IsActive,
    DateTime CreatedAt);

public sealed record CreateAccountRequest(
    string Username,
    string FullName,
    string Phone,
    string Role);

public interface IAccountManagementService
{
    Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(
        string? searchTerm = null,
        string? roleFilter = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> CreateAccountAsync(
        CreateAccountRequest request,
        SecureString password,
        SecureString confirmPassword,
        CancellationToken cancellationToken = default);

    Task<OperationResult> SetAccountActiveAsync(
        int accountId,
        bool isActive,
        CancellationToken cancellationToken = default);
}
