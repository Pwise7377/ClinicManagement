using System.Data.Common;
using System.Security;
using ClinicManagement.App.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Authentication;

public sealed class AuthService : IAuthService
{
    private const int MinPasswordLength = 6;
    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ISessionContext _sessionContext;
    private readonly IAccountSeeder? _accountSeeder;

    public AuthService(
        Func<ClinicDbContext> dbContextFactory,
        IPasswordHasher passwordHasher,
        ISessionContext sessionContext,
        IAccountSeeder? accountSeeder = null)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _accountSeeder = accountSeeder;
    }

    public async Task<AuthResult> AuthenticateAsync(
        string username,
        SecureString password,
        CancellationToken cancellationToken = default)
    {
        var normalizedUsername = username?.Trim() ?? string.Empty;
        if (normalizedUsername.Length == 0 || password is null || password.Length == 0)
        {
            return AuthResult.Failure(
                AuthFailureReason.InvalidInput,
                "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.");
        }

        try
        {
            if (_accountSeeder is not null)
            {
                await _accountSeeder.EnsureSeededAsync(cancellationToken);
            }

            await using var dbContext = _dbContextFactory();

            var account = await dbContext.Accounts
                .AsNoTracking()
                .Include(a => a.Doctor)
                .FirstOrDefaultAsync(a => a.Username == normalizedUsername, cancellationToken);

            if (account is null || !VerifySecurePassword(password, account.PasswordHash))
            {
                return AuthResult.Failure(
                    AuthFailureReason.InvalidCredentials,
                    "Tên đăng nhập hoặc mật khẩu không đúng.");
            }

            if (!account.IsActive)
            {
                return AuthResult.Failure(
                    AuthFailureReason.AccountInactive,
                    "Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.");
            }

            // Khóa ở bên nào (tài khoản hoặc hồ sơ nhân sự gắn kèm) cũng chặn đăng nhập.
            var personnelLocked = account.Doctor is { IsActive: false }
                || await dbContext.StaffMembers
                    .AsNoTracking()
                    .AnyAsync(s => s.AccountId == account.AccountId && !s.IsActive, cancellationToken);
            if (personnelLocked)
            {
                return AuthResult.Failure(
                    AuthFailureReason.AccountInactive,
                    "Hồ sơ nhân sự gắn với tài khoản này đã bị khóa. Vui lòng liên hệ quản trị viên.");
            }

            if (!AccountRoles.TryParseShellRole(account.Role, out var shellRole))
            {
                return AuthResult.Failure(
                    AuthFailureReason.UnsupportedRole,
                    "Vai trò tài khoản không hợp lệ. Vui lòng liên hệ quản trị viên.");
            }

            var displayName = string.IsNullOrWhiteSpace(account.FullName)
                ? account.Username
                : account.FullName.Trim();

            var session = new UserSession(
                account.AccountId,
                account.Username,
                displayName,
                account.Role,
                shellRole,
                account.Doctor?.DoctorId);

            _sessionContext.SetSession(session);
            return AuthResult.Success(session);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            return AuthResult.Failure(
                AuthFailureReason.ServiceUnavailable,
                "Không thể kết nối cơ sở dữ liệu. Vui lòng kiểm tra cấu hình và thử lại.");
        }
    }

    public async Task<OperationResult> ChangePasswordAsync(
        SecureString currentPassword,
        SecureString newPassword,
        SecureString confirmPassword,
        CancellationToken cancellationToken = default)
    {
        var session = _sessionContext.CurrentSession;
        if (session is null)
        {
            return OperationResult.Failure("Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");
        }

        if (currentPassword is null || currentPassword.Length == 0)
        {
            return OperationResult.Failure("Vui lòng nhập mật khẩu hiện tại.");
        }

        if (newPassword is null || newPassword.Length < MinPasswordLength)
        {
            return OperationResult.Failure($"Mật khẩu mới phải có ít nhất {MinPasswordLength} ký tự.");
        }

        if (confirmPassword is null || !SecureStringHelper.AreEqual(newPassword, confirmPassword))
        {
            return OperationResult.Failure("Mật khẩu xác nhận không khớp với mật khẩu mới.");
        }

        if (SecureStringHelper.AreEqual(currentPassword, newPassword))
        {
            return OperationResult.Failure("Mật khẩu mới không được trùng với mật khẩu hiện tại.");
        }

        try
        {
            await using var dbContext = _dbContextFactory();

            var account = await dbContext.Accounts
                .FirstOrDefaultAsync(a => a.AccountId == session.AccountId, cancellationToken);

            if (account is null)
            {
                return OperationResult.Failure("Không tìm thấy tài khoản hiện tại.");
            }

            if (!account.IsActive)
            {
                return OperationResult.Failure("Tài khoản đã bị khóa. Không thể đổi mật khẩu.");
            }

            if (!VerifySecurePassword(currentPassword, account.PasswordHash))
            {
                return OperationResult.Failure("Mật khẩu hiện tại không đúng.");
            }

            account.PasswordHash = SecureStringHelper.UseChars(newPassword, chars => _passwordHasher.Hash(chars));
            await dbContext.SaveChangesAsync(cancellationToken);

            return OperationResult.Success("Đổi mật khẩu thành công.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            return OperationResult.Failure("Không thể cập nhật mật khẩu lúc này. Vui lòng thử lại.");
        }
    }

    public void Logout()
    {
        _sessionContext.ClearSession();
    }

    private bool VerifySecurePassword(SecureString securePassword, string storedHash) =>
        SecureStringHelper.UseChars(securePassword, chars => _passwordHasher.Verify(chars, storedHash));
}
