using System.Data.Common;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authentication;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Staff;

/// <summary>
/// Decorates the account seeder: after demo accounts exist, creates the matching personnel profiles
/// (Doctor / StaffMember) so the demo "doctor" account has a Doctor row (UserSession.DoctorId) and
/// the staff screen is not empty. Runs only while BOTH Doctor and StaffMember tables are empty.
/// </summary>
public sealed class StaffProfileSeeder : IAccountSeeder
{
    private readonly IAccountSeeder _inner;
    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly SemaphoreSlim _sync = new(1, 1);
    private volatile bool _seeded;

    public StaffProfileSeeder(IAccountSeeder inner, Func<ClinicDbContext> dbContextFactory)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task EnsureSeededAsync(CancellationToken cancellationToken = default)
    {
        await _inner.EnsureSeededAsync(cancellationToken);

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

            await using var db = _dbContextFactory();
            if (!await db.Database.CanConnectAsync(cancellationToken))
            {
                return;
            }

            if (await db.Doctors.AnyAsync(cancellationToken) || await db.StaffMembers.AnyAsync(cancellationToken))
            {
                _seeded = true;
                return;
            }

            var accountIds = await db.Accounts.AsNoTracking()
                .Where(a => a.Username == "doctor" || a.Username == "admin" || a.Username == "receptionist")
                .Select(a => new { a.Username, a.AccountId, a.Role })
                .ToListAsync(cancellationToken);

            int? AccountFor(string username, string role) =>
                accountIds.FirstOrDefault(a => a.Username == username && a.Role == role)?.AccountId;

            var specialtyIds = await db.Specialties.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SpecialtyId)
                .Select(s => s.SpecialtyId)
                .ToListAsync(cancellationToken);

            var now = DateTime.Now;

            if (specialtyIds.Count > 0)
            {
                // Specialty slots follow the catalog order (Nội tổng quát, Nhi khoa, Tim mạch, ..., Mắt); clamp if the catalog is smaller.
                int Specialty(int slot) => specialtyIds[Math.Min(slot, specialtyIds.Count - 1)];

                db.Doctors.AddRange(
                    NewDoctor("BS. Nguyễn Văn An", "0903111222", Specialty(0), 22_000_000m, 18m, AccountFor("doctor", AccountRoles.Doctor), now),
                    NewDoctor("BS. Lê Thị Mai", "0912333444", Specialty(1), 20_000_000m, 15m, null, now),
                    NewDoctor("BS. Lê Quốc Khánh", "0988555666", Specialty(2), 25_000_000m, 20m, null, now),
                    NewDoctor("BS. Võ Hoàng Nam", "0977222333", Specialty(4), 18_500_000m, 15m, null, now));
            }

            db.StaffMembers.AddRange(
                NewStaff("Quản trị viên hệ thống", "0908000111", AccountRoles.Admin, AccountFor("admin", AccountRoles.Admin),
                    "Quản trị hệ thống và cấu hình danh mục phòng khám", now),
                NewStaff("Trần Thị Bình", "0901222333", AccountRoles.Receptionist, AccountFor("receptionist", AccountRoles.Receptionist),
                    "Trưởng quầy tiếp đón — phụ trách thu ngân ca sáng", now),
                NewStaff("Đoàn Thanh Phúc", "0939888999", AccountRoles.Receptionist, null,
                    "Lễ tân mới thử việc — chờ gắn tài khoản đăng nhập", now));

            await db.SaveChangesAsync(cancellationToken);
            _seeded = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            // Database may not be migrated yet (or another instance seeded first); never crash startup/login.
        }
        finally
        {
            _sync.Release();
        }
    }

    private static Doctor NewDoctor(string fullName, string phone, int specialtyId, decimal baseSalary, decimal shareRate, int? accountId, DateTime createdAt) => new()
    {
        FullName = fullName,
        Phone = phone,
        SpecialtyId = specialtyId,
        BaseSalary = baseSalary,
        RevenueShareRate = shareRate,
        AccountId = accountId,
        IsActive = true,
        CreatedAt = createdAt
    };

    private static StaffMember NewStaff(string fullName, string phone, string role, int? accountId, string note, DateTime createdAt) => new()
    {
        FullName = fullName,
        Phone = phone,
        Role = role,
        AccountId = accountId,
        Note = note,
        IsActive = true,
        CreatedAt = createdAt
    };
}
