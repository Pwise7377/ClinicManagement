using System.Data.Common;
using System.Security;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Authentication;

public sealed class AccountManagementService : IAccountManagementService
{
    private const int MinUsernameLength = 3;
    private const int MaxUsernameLength = 50;
    private const int MaxFullNameLength = 100;
    private const int MinPhoneLength = 9;
    private const int MaxPhoneLength = 15;
    private const int MinPasswordLength = 6;

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ISessionContext _sessionContext;
    private readonly IAuthorizationService _authorizationService;

    public AccountManagementService(
        Func<ClinicDbContext> dbContextFactory,
        IPasswordHasher passwordHasher,
        ISessionContext sessionContext,
        IAuthorizationService authorizationService)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _authorizationService = authorizationService ?? throw new ArgumentNullException(nameof(authorizationService));
    }

    public async Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(
        string? searchTerm = null,
        string? roleFilter = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAccounts);

        await using var dbContext = _dbContextFactory();

        IQueryable<Account> query = dbContext.Accounts.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(roleFilter) && AccountRoles.IsKnownRole(roleFilter))
        {
            query = query.Where(a => a.Role == roleFilter);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var keyword = searchTerm.Trim();
            query = query.Where(a =>
                a.Username.Contains(keyword) ||
                a.FullName.Contains(keyword) ||
                a.Phone.Contains(keyword));
        }

        return await query
            .OrderByDescending(a => a.IsActive)
            .ThenBy(a => a.Username)
            .Select(a => new AccountSummary(
                a.AccountId,
                a.Username,
                a.FullName,
                a.Phone,
                a.Role,
                a.IsActive,
                a.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<OperationResult> CreateAccountAsync(
        CreateAccountRequest request,
        SecureString password,
        SecureString confirmPassword,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAccounts);
        ArgumentNullException.ThrowIfNull(request);

        var username = request.Username?.Trim() ?? string.Empty;
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = request.Phone?.Trim() ?? string.Empty;
        var role = request.Role?.Trim() ?? string.Empty;

        if (username.Length < MinUsernameLength || username.Length > MaxUsernameLength || username.Any(char.IsWhiteSpace))
        {
            return OperationResult.Failure(
                $"Tên đăng nhập phải từ {MinUsernameLength} đến {MaxUsernameLength} ký tự và không chứa khoảng trắng.");
        }

        if (fullName.Length == 0 || fullName.Length > MaxFullNameLength)
        {
            return OperationResult.Failure($"Họ và tên không được trống và tối đa {MaxFullNameLength} ký tự.");
        }

        if (phone.Length < MinPhoneLength || phone.Length > MaxPhoneLength || !phone.All(char.IsAsciiDigit))
        {
            return OperationResult.Failure($"Số điện thoại phải gồm {MinPhoneLength} đến {MaxPhoneLength} chữ số.");
        }

        if (!AccountRoles.IsKnownRole(role))
        {
            return OperationResult.Failure("Vai trò không hợp lệ. Chỉ chấp nhận Admin, Doctor hoặc Receptionist.");
        }

        if (password is null || password.Length < MinPasswordLength)
        {
            return OperationResult.Failure($"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự.");
        }

        if (confirmPassword is null || !SecureStringHelper.AreEqual(password, confirmPassword))
        {
            return OperationResult.Failure("Mật khẩu xác nhận không khớp.");
        }

        try
        {
            await using var dbContext = _dbContextFactory();

            var normalizedLower = username.ToLower();
            var exists = await dbContext.Accounts
                .AsNoTracking()
                .AnyAsync(a => a.Username.ToLower() == normalizedLower, cancellationToken);

            if (exists)
            {
                return OperationResult.Failure("Tên đăng nhập đã tồn tại. Vui lòng chọn tên khác.");
            }

            var passwordHash = SecureStringHelper.UseChars(password, chars => _passwordHasher.Hash(chars));
            var account = new Account
            {
                Username = username,
                PasswordHash = passwordHash,
                FullName = fullName,
                Phone = phone,
                Role = role,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            dbContext.Accounts.Add(account);
            await dbContext.SaveChangesAsync(cancellationToken);

            return OperationResult.Success($"Đã tạo tài khoản \"{username}\" thành công.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DbUpdateException)
        {
            return OperationResult.Failure("Không thể tạo tài khoản. Tên đăng nhập có thể đã tồn tại.");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            return OperationResult.Failure("Không thể kết nối cơ sở dữ liệu. Vui lòng thử lại.");
        }
    }

    public async Task<OperationResult> SetAccountActiveAsync(
        int accountId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageAccounts);

        if (!isActive && _sessionContext.CurrentSession?.AccountId == accountId)
        {
            return OperationResult.Failure("Không thể tự khóa tài khoản đang đăng nhập.");
        }

        try
        {
            await using var dbContext = _dbContextFactory();

            var account = await dbContext.Accounts
                .FirstOrDefaultAsync(a => a.AccountId == accountId, cancellationToken);

            if (account is null)
            {
                return OperationResult.Failure("Không tìm thấy tài khoản.");
            }

            if (account.IsActive == isActive)
            {
                return OperationResult.Success(isActive ? "Tài khoản đang ở trạng thái hoạt động." : "Tài khoản đã bị khóa.");
            }

            if (!isActive && string.Equals(account.Role, AccountRoles.Admin, StringComparison.Ordinal))
            {
                var activeAdminCount = await dbContext.Accounts
                    .CountAsync(a => a.Role == AccountRoles.Admin && a.IsActive, cancellationToken);

                if (activeAdminCount <= 1)
                {
                    return OperationResult.Failure("Không thể khóa tài khoản quản trị viên hoạt động cuối cùng.");
                }
            }

            account.IsActive = isActive;
            await dbContext.SaveChangesAsync(cancellationToken);

            return OperationResult.Success(isActive
                ? $"Đã mở khóa tài khoản \"{account.Username}\"."
                : $"Đã khóa tài khoản \"{account.Username}\".");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            return OperationResult.Failure("Không thể cập nhật trạng thái tài khoản lúc này. Vui lòng thử lại.");
        }
    }
}
