using System.Data.Common;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Authentication;

public sealed class AccountSeeder : IAccountSeeder
{
    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IPasswordHasher _passwordHasher;
    private readonly SemaphoreSlim _sync = new(1, 1);
    private volatile bool _seeded;

    public AccountSeeder(Func<ClinicDbContext> dbContextFactory, IPasswordHasher passwordHasher)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
    }

    public async Task EnsureSeededAsync(CancellationToken cancellationToken = default)
    {
        if (_seeded)
        {
            return;
        }

        await _sync.WaitAsync(cancellationToken);
        try
        {
            if (_seeded)
            {
                return;
            }

            await using var dbContext = _dbContextFactory();
            if (!await dbContext.Database.CanConnectAsync(cancellationToken))
            {
                return;
            }

            if (await dbContext.Accounts.AnyAsync(cancellationToken))
            {
                _seeded = true;
                return;
            }

            var createdAt = DateTime.UtcNow;
            var demoAccounts = new[]
            {
                CreateAccount("admin", "Admin@123", "Quản trị viên hệ thống", "0900000001", AccountRoles.Admin, true, createdAt),
                CreateAccount("doctor", "Doctor@123", "Bác sĩ Nguyễn Văn An", "0900000002", AccountRoles.Doctor, true, createdAt),
                CreateAccount("receptionist", "Reception@123", "Lễ tân Trần Thị Bình", "0900000003", AccountRoles.Receptionist, true, createdAt),
                CreateAccount("locked", "Locked@123", "Tài khoản tạm khóa", "0900000004", AccountRoles.Receptionist, false, createdAt)
            };

            dbContext.Accounts.AddRange(demoAccounts);
            await dbContext.SaveChangesAsync(cancellationToken);
            _seeded = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            // Database may not be created or migrated yet; do not crash startup.
        }
        finally
        {
            _sync.Release();
        }
    }

    private Account CreateAccount(
        string username,
        string initialPassword,
        string fullName,
        string phone,
        string role,
        bool isActive,
        DateTime createdAt) => new()
        {
            Username = username,
            PasswordHash = _passwordHasher.Hash(initialPassword),
            FullName = fullName,
            Phone = phone,
            Role = role,
            IsActive = isActive,
            CreatedAt = createdAt
        };
}
