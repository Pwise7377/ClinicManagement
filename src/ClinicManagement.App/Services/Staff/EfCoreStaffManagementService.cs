using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClinicManagement.App.Services.Staff;

public sealed partial class EfCoreStaffManagementService : IStaffManagementService
{
    private const int MaxFullNameLength = 100;
    private const int MaxNoteLength = 200;
    private const decimal MaxBaseSalary = 999_999_999_999_999_999m; // Doctor.BaseSalary: decimal(18,0)

    private const string ConcurrencyConflictMessage =
        "Dữ liệu vừa được quản trị viên khác thay đổi (ví dụ tài khoản vừa được gắn cho người khác). Vui lòng tải lại danh sách và thử lại.";

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionContext _sessionContext;

    public EfCoreStaffManagementService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService,
        ISessionContext sessionContext)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(sessionContext);
        _dbContextFactory = dbContextFactory;
        _authorizationService = authorizationService;
        _sessionContext = sessionContext;
    }

    public bool IsMockDataSource => false;

    #region Lookups

    // NOTE: ClinicDialogService calls GetSpecialtyOptionsAsync / GetLinkableAccountsAsync with GetAwaiter().GetResult() on the
    // UI thread. Awaiting on the Dispatcher context there deadlocks, so the work is moved to the thread pool (no sync context).
    public Task<IReadOnlyList<StaffSpecialtyOption>> GetSpecialtyOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);
        return Task.Run(() => LoadSpecialtyOptionsAsync(cancellationToken), cancellationToken);
    }

    private async Task<IReadOnlyList<StaffSpecialtyOption>> LoadSpecialtyOptionsAsync(CancellationToken cancellationToken)
    {
        await using var db = _dbContextFactory();

        return await db.Specialties
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.SpecialtyId)
            .Select(s => new StaffSpecialtyOption(s.SpecialtyId, FormatSpecialtyCode(s.SpecialtyId), s.Name))
            .ToListAsync(cancellationToken);
    }

    public Task<IReadOnlyList<LinkableAccountOption>> GetLinkableAccountsAsync(
        string requiredRole,
        int? includeAccountId = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);
        return Task.Run(() => LoadLinkableAccountsAsync(requiredRole, includeAccountId, cancellationToken), cancellationToken);
    }

    private async Task<IReadOnlyList<LinkableAccountOption>> LoadLinkableAccountsAsync(
        string requiredRole,
        int? includeAccountId,
        CancellationToken cancellationToken)
    {
        await using var db = _dbContextFactory();

        var accounts = await db.Accounts
            .AsNoTracking()
            .Where(a => a.Role == requiredRole)
            .Select(a => new { a.AccountId, a.Username, a.FullName, a.Role, a.IsActive })
            .ToListAsync(cancellationToken);

        var owners = await LoadAccountOwnersAsync(db, cancellationToken);

        return accounts
            .Where(a => !owners.ContainsKey(a.AccountId) || (includeAccountId.HasValue && a.AccountId == includeAccountId.Value))
            .OrderBy(a => a.Username, StringComparer.OrdinalIgnoreCase)
            .Select(a => new LinkableAccountOption(
                a.AccountId,
                a.Username,
                a.FullName,
                a.Role,
                a.IsActive,
                owners.TryGetValue(a.AccountId, out var owner) ? owner : null))
            .ToList();
    }

    public async Task<StaffOverviewStats> GetOverviewStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();

        var totalDoctors = await db.Doctors.AsNoTracking().CountAsync(cancellationToken);
        var activeDoctors = await db.Doctors.AsNoTracking().CountAsync(d => d.IsActive, cancellationToken);
        var linkedDoctors = await db.Doctors.AsNoTracking().CountAsync(d => d.AccountId != null, cancellationToken);
        var totalStaff = await db.StaffMembers.AsNoTracking().CountAsync(cancellationToken);
        var activeStaff = await db.StaffMembers.AsNoTracking().CountAsync(s => s.IsActive, cancellationToken);
        var linkedStaff = await db.StaffMembers.AsNoTracking().CountAsync(s => s.AccountId != null, cancellationToken);
        var activeSalary = await db.Doctors.AsNoTracking()
            .Where(d => d.IsActive)
            .SumAsync(d => d.BaseSalary, cancellationToken);

        var linked = linkedDoctors + linkedStaff;
        return new StaffOverviewStats(
            TotalDoctors: totalDoctors,
            ActiveDoctors: activeDoctors,
            TotalStaffMembers: totalStaff,
            ActiveStaffMembers: activeStaff,
            LinkedAccountsCount: linked,
            UnlinkedPersonnelCount: totalDoctors + totalStaff - linked,
            TotalActiveDoctorBaseSalary: activeSalary);
    }

    #endregion

    #region Doctors

    public async Task<IReadOnlyList<DoctorListItem>> GetDoctorsAsync(
        DoctorQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();

        var source = db.Doctors.AsNoTracking();
        if (query.SpecialtyId.HasValue && query.SpecialtyId.Value > 0)
        {
            var specialtyId = query.SpecialtyId.Value;
            source = source.Where(d => d.SpecialtyId == specialtyId);
        }

        if (query.IsActiveFilter.HasValue)
        {
            var isActive = query.IsActiveFilter.Value;
            source = source.Where(d => d.IsActive == isActive);
        }

        var items = await ProjectDoctors(source.OrderByDescending(d => d.IsActive).ThenBy(d => d.DoctorId))
            .ToListAsync(cancellationToken);

        // Code (BSxx) is not a DB column, so the keyword filter runs in memory — personnel tables are small.
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            items = items.Where(d =>
                    d.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || d.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || d.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(d.Username) && d.Username.Contains(term, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        return items;
    }

    public async Task<StaffOperationResult<DoctorListItem>> SaveDoctorAsync(
        DoctorSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);
        ArgumentNullException.ThrowIfNull(request);

        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = NormalizePhone(request.Phone);

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return StaffOperationResult<DoctorListItem>.Failure("Vui lòng nhập họ tên bác sĩ.");
        }

        var lengthError = CheckLength(fullName, MaxFullNameLength, "Họ tên bác sĩ");
        if (lengthError is not null)
        {
            return StaffOperationResult<DoctorListItem>.Failure(lengthError);
        }

        if (!IsValidVietnamesePhone(phone))
        {
            return StaffOperationResult<DoctorListItem>.Failure("Số điện thoại không hợp lệ (cần 10 chữ số bắt đầu bằng 0).");
        }

        if (request.BaseSalary < 0)
        {
            return StaffOperationResult<DoctorListItem>.Failure("Lương cứng không được là số âm.");
        }

        if (request.BaseSalary > MaxBaseSalary)
        {
            return StaffOperationResult<DoctorListItem>.Failure("Lương cứng vượt quá giá trị cho phép.");
        }

        if (request.RevenueShareRate < 0 || request.RevenueShareRate > 100)
        {
            return StaffOperationResult<DoctorListItem>.Failure("Tỷ lệ chia doanh thu phải nằm trong khoảng 0% – 100%.");
        }

        await using var db = _dbContextFactory();

        // Serializable: the "account is free" check and the save must not interleave with another admin's link.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var specialtyState = await db.Specialties.AsNoTracking()
                .Where(s => s.SpecialtyId == request.SpecialtyId)
                .Select(s => (bool?)s.IsActive)
                .FirstOrDefaultAsync(cancellationToken);
            if (specialtyState is null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, "Vui lòng chọn chuyên khoa hợp lệ (BR-04).");
            }

            if (specialtyState == false)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, "Chuyên khoa được chọn đang ngưng sử dụng (BR-04).");
            }

            var (accountError, account) = await ValidateAccountAssignmentAsync(
                db, request.AccountId, AccountRoles.Doctor, request.DoctorId, staffId: null, cancellationToken);
            if (accountError is not null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, accountError);
            }

            Doctor entity;
            if (request.DoctorId.HasValue)
            {
                var existing = await db.Doctors.FirstOrDefaultAsync(d => d.DoctorId == request.DoctorId.Value, cancellationToken);
                if (existing is null)
                {
                    return await RollbackAndFailAsync<DoctorListItem>(transaction, "Không tìm thấy hồ sơ bác sĩ cần cập nhật.");
                }

                entity = existing;
            }
            else
            {
                entity = new Doctor();
                db.Doctors.Add(entity);
            }

            entity.FullName = fullName;
            entity.Phone = phone;
            entity.SpecialtyId = request.SpecialtyId;
            entity.BaseSalary = request.BaseSalary;
            entity.RevenueShareRate = request.RevenueShareRate;
            entity.AccountId = request.AccountId;
            entity.IsActive = request.IsActive;

            var syncError = SyncAccountStatus(account, entity.IsActive);
            if (syncError is not null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, syncError);
            }

            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadDoctorItemAsync(db, entity.DoctorId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var message = request.DoctorId.HasValue
                ? $"Đã cập nhật hồ sơ bác sĩ {item.Code} — {item.FullName}."
                : $"Đã thêm bác sĩ mới {item.Code} — {item.FullName}.";
            return StaffOperationResult<DoctorListItem>.Success(message, item);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return StaffOperationResult<DoctorListItem>.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    public async Task<StaffOperationResult<DoctorListItem>> ToggleDoctorStatusAsync(
        int doctorId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();

        var existing = await db.Doctors.FirstOrDefaultAsync(d => d.DoctorId == doctorId, cancellationToken);
        if (existing is null)
        {
            return StaffOperationResult<DoctorListItem>.Failure("Không tìm thấy hồ sơ bác sĩ.");
        }

        var nextActive = !existing.IsActive;
        var syncError = await SyncLinkedAccountAsync(db, existing.AccountId, nextActive, cancellationToken);
        if (syncError is not null)
        {
            return StaffOperationResult<DoctorListItem>.Failure(syncError);
        }

        existing.IsActive = nextActive;
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadDoctorItemAsync(db, doctorId, cancellationToken);
        var verb = item.IsActive ? "mở khóa hoạt động" : "khóa";
        return StaffOperationResult<DoctorListItem>.Success($"Đã {verb} bác sĩ {item.Code} — {item.FullName}.", item);
    }

    public async Task<StaffOperationResult<DoctorListItem>> LinkDoctorAccountAsync(
        int doctorId,
        int? accountId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var existing = await db.Doctors.FirstOrDefaultAsync(d => d.DoctorId == doctorId, cancellationToken);
            if (existing is null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, "Không tìm thấy hồ sơ bác sĩ.");
            }

            var (accountError, account) = await ValidateAccountAssignmentAsync(
                db, accountId, AccountRoles.Doctor, doctorId, staffId: null, cancellationToken);
            if (accountError is not null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, accountError);
            }

            existing.AccountId = accountId;

            // A locked person must not get a working login just by being linked to an active account.
            var syncError = existing.IsActive ? null : SyncAccountStatus(account, isActive: false);
            if (syncError is not null)
            {
                return await RollbackAndFailAsync<DoctorListItem>(transaction, syncError);
            }

            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadDoctorItemAsync(db, doctorId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var message = account is not null
                ? $"Đã gắn tài khoản @{account.Username} cho {item.FullName}."
                : $"Đã gỡ liên kết tài khoản đăng nhập của {item.FullName}.";
            return StaffOperationResult<DoctorListItem>.Success(message, item);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return StaffOperationResult<DoctorListItem>.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    #endregion

    #region Staff members

    public async Task<IReadOnlyList<StaffMemberListItem>> GetStaffMembersAsync(
        StaffMemberQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();

        var source = db.StaffMembers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.RoleFilter))
        {
            var role = query.RoleFilter;
            source = source.Where(s => s.Role == role);
        }

        if (query.IsActiveFilter.HasValue)
        {
            var isActive = query.IsActiveFilter.Value;
            source = source.Where(s => s.IsActive == isActive);
        }

        var items = await ProjectStaffMembers(source.OrderByDescending(s => s.IsActive).ThenBy(s => s.StaffId))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            items = items.Where(s =>
                    s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(s.Username) && s.Username.Contains(term, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        return items;
    }

    public async Task<StaffOperationResult<StaffMemberListItem>> SaveStaffMemberAsync(
        StaffMemberSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);
        ArgumentNullException.ThrowIfNull(request);

        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = NormalizePhone(request.Phone);
        var note = request.Note?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return StaffOperationResult<StaffMemberListItem>.Failure("Vui lòng nhập họ tên nhân viên.");
        }

        var lengthError = CheckLength(fullName, MaxFullNameLength, "Họ tên nhân viên")
            ?? CheckLength(note, MaxNoteLength, "Ghi chú");
        if (lengthError is not null)
        {
            return StaffOperationResult<StaffMemberListItem>.Failure(lengthError);
        }

        if (!IsValidVietnamesePhone(phone))
        {
            return StaffOperationResult<StaffMemberListItem>.Failure("Số điện thoại không hợp lệ (cần 10 chữ số bắt đầu bằng 0).");
        }

        if (request.Role is not (AccountRoles.Receptionist or AccountRoles.Admin))
        {
            return StaffOperationResult<StaffMemberListItem>.Failure("Vai trò nhân viên phải là Lễ tân hoặc Quản trị viên.");
        }

        await using var db = _dbContextFactory();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var (accountError, account) = await ValidateAccountAssignmentAsync(
                db, request.AccountId, request.Role, doctorId: null, request.StaffId, cancellationToken);
            if (accountError is not null)
            {
                return await RollbackAndFailAsync<StaffMemberListItem>(transaction, accountError);
            }

            StaffMember entity;
            if (request.StaffId.HasValue)
            {
                var existing = await db.StaffMembers.FirstOrDefaultAsync(s => s.StaffId == request.StaffId.Value, cancellationToken);
                if (existing is null)
                {
                    return await RollbackAndFailAsync<StaffMemberListItem>(transaction, "Không tìm thấy hồ sơ nhân viên cần cập nhật.");
                }

                entity = existing;
            }
            else
            {
                entity = new StaffMember();
                db.StaffMembers.Add(entity);
            }

            entity.FullName = fullName;
            entity.Phone = phone;
            entity.Role = request.Role;
            entity.AccountId = request.AccountId;
            entity.Note = note;
            entity.IsActive = request.IsActive;

            var syncError = SyncAccountStatus(account, entity.IsActive);
            if (syncError is not null)
            {
                return await RollbackAndFailAsync<StaffMemberListItem>(transaction, syncError);
            }

            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadStaffItemAsync(db, entity.StaffId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var message = request.StaffId.HasValue
                ? $"Đã cập nhật nhân viên {item.Code} — {item.FullName}."
                : $"Đã thêm nhân viên mới {item.Code} — {item.FullName}.";
            return StaffOperationResult<StaffMemberListItem>.Success(message, item);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return StaffOperationResult<StaffMemberListItem>.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    public async Task<StaffOperationResult<StaffMemberListItem>> ToggleStaffMemberStatusAsync(
        int staffId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();

        var existing = await db.StaffMembers.FirstOrDefaultAsync(s => s.StaffId == staffId, cancellationToken);
        if (existing is null)
        {
            return StaffOperationResult<StaffMemberListItem>.Failure("Không tìm thấy hồ sơ nhân viên.");
        }

        var nextActive = !existing.IsActive;
        var syncError = await SyncLinkedAccountAsync(db, existing.AccountId, nextActive, cancellationToken);
        if (syncError is not null)
        {
            return StaffOperationResult<StaffMemberListItem>.Failure(syncError);
        }

        existing.IsActive = nextActive;
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadStaffItemAsync(db, staffId, cancellationToken);
        var verb = item.IsActive ? "mở khóa hoạt động" : "khóa";
        return StaffOperationResult<StaffMemberListItem>.Success($"Đã {verb} nhân viên {item.Code} — {item.FullName}.", item);
    }

    public async Task<StaffOperationResult<StaffMemberListItem>> LinkStaffAccountAsync(
        int staffId,
        int? accountId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageStaff);

        await using var db = _dbContextFactory();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var existing = await db.StaffMembers.FirstOrDefaultAsync(s => s.StaffId == staffId, cancellationToken);
            if (existing is null)
            {
                return await RollbackAndFailAsync<StaffMemberListItem>(transaction, "Không tìm thấy hồ sơ nhân viên.");
            }

            var (accountError, account) = await ValidateAccountAssignmentAsync(
                db, accountId, existing.Role, doctorId: null, staffId, cancellationToken);
            if (accountError is not null)
            {
                return await RollbackAndFailAsync<StaffMemberListItem>(transaction, accountError);
            }

            existing.AccountId = accountId;

            var syncError = existing.IsActive ? null : SyncAccountStatus(account, isActive: false);
            if (syncError is not null)
            {
                return await RollbackAndFailAsync<StaffMemberListItem>(transaction, syncError);
            }

            await db.SaveChangesAsync(cancellationToken);

            var item = await LoadStaffItemAsync(db, staffId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var message = account is not null
                ? $"Đã gắn tài khoản @{account.Username} cho {item.FullName}."
                : $"Đã gỡ liên kết tài khoản đăng nhập của {item.FullName}.";
            return StaffOperationResult<StaffMemberListItem>.Success(message, item);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            await RollbackQuietlyAsync(transaction);
            return StaffOperationResult<StaffMemberListItem>.Failure(ConcurrencyConflictMessage);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    #endregion

    #region Account helpers

    /// <summary>
    /// Returns an error message (or null) plus the tracked Account when one is requested.
    /// Must run inside the caller's Serializable transaction so the "owned by someone else" check stays valid until commit.
    /// </summary>
    private static async Task<(string? Error, Account? Account)> ValidateAccountAssignmentAsync(
        ClinicDbContext db,
        int? accountId,
        string expectedRole,
        int? doctorId,
        int? staffId,
        CancellationToken cancellationToken)
    {
        if (!accountId.HasValue)
        {
            return (null, null);
        }

        var id = accountId.Value;
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id, cancellationToken);
        if (account is null)
        {
            return ("Tài khoản đăng nhập được chọn không tồn tại.", null);
        }

        if (!string.Equals(account.Role, expectedRole, StringComparison.Ordinal))
        {
            return ($"Tài khoản @{account.Username} không khớp vai trò yêu cầu ({expectedRole}).", null);
        }

        // One account belongs to at most one person across BOTH tables (new records use id 0, which never matches).
        var excludeDoctorId = doctorId ?? 0;
        var otherDoctorName = await db.Doctors.AsNoTracking()
            .Where(d => d.AccountId == id && d.DoctorId != excludeDoctorId)
            .Select(d => d.FullName)
            .FirstOrDefaultAsync(cancellationToken);
        if (otherDoctorName is not null)
        {
            return ($"Tài khoản @{account.Username} đã được gắn cho {otherDoctorName}.", null);
        }

        var excludeStaffId = staffId ?? 0;
        var otherStaffName = await db.StaffMembers.AsNoTracking()
            .Where(s => s.AccountId == id && s.StaffId != excludeStaffId)
            .Select(s => s.FullName)
            .FirstOrDefaultAsync(cancellationToken);
        if (otherStaffName is not null)
        {
            return ($"Tài khoản @{account.Username} đã được gắn cho {otherStaffName}.", null);
        }

        return (null, account);
    }

    /// <summary>Mirrors the personnel status onto the (tracked) linked account; refuses to lock the signed-in admin's own account.</summary>
    private string? SyncAccountStatus(Account? account, bool isActive)
    {
        if (account is null)
        {
            return null;
        }

        if (!isActive && _sessionContext.CurrentSession?.AccountId == account.AccountId)
        {
            return "Không thể khóa nhân sự đang gắn với tài khoản bạn đang đăng nhập.";
        }

        account.IsActive = isActive;
        return null;
    }

    private async Task<string?> SyncLinkedAccountAsync(
        ClinicDbContext db,
        int? accountId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        if (!accountId.HasValue)
        {
            return null;
        }

        var id = accountId.Value;
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id, cancellationToken);
        return SyncAccountStatus(account, isActive);
    }

    private static async Task<Dictionary<int, string>> LoadAccountOwnersAsync(
        ClinicDbContext db,
        CancellationToken cancellationToken)
    {
        var doctors = await db.Doctors.AsNoTracking()
            .Where(d => d.AccountId != null)
            .Select(d => new { d.AccountId, d.DoctorId, d.FullName })
            .ToListAsync(cancellationToken);
        var staff = await db.StaffMembers.AsNoTracking()
            .Where(s => s.AccountId != null)
            .Select(s => new { s.AccountId, s.StaffId, s.FullName })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, string>();
        foreach (var d in doctors)
        {
            if (d.AccountId is int accountId)
            {
                map[accountId] = $"{FormatDoctorCode(d.DoctorId)} — {d.FullName}";
            }
        }

        foreach (var s in staff)
        {
            if (s.AccountId is int accountId)
            {
                map[accountId] = $"{FormatStaffCode(s.StaffId)} — {s.FullName}";
            }
        }

        return map;
    }

    #endregion

    #region Shared helpers

    private static async Task<StaffOperationResult<T>> RollbackAndFailAsync<T>(IDbContextTransaction transaction, string message)
    {
        await transaction.RollbackAsync(CancellationToken.None);
        return StaffOperationResult<T>.Failure(message);
    }

    // After a deadlock-victim error the server may already have ended the transaction; a failed rollback must not hide the real error.
    private static async Task RollbackQuietlyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
        }
    }

    // 1205 = deadlock victim, 2601/2627 = unique index violation (two admins linking the same account).
    private static bool IsConcurrencyConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 or 2601 or 2627 })
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<DoctorListItem> LoadDoctorItemAsync(ClinicDbContext db, int doctorId, CancellationToken cancellationToken) =>
        await ProjectDoctors(db.Doctors.AsNoTracking().Where(d => d.DoctorId == doctorId)).FirstAsync(cancellationToken);

    private static async Task<StaffMemberListItem> LoadStaffItemAsync(ClinicDbContext db, int staffId, CancellationToken cancellationToken) =>
        await ProjectStaffMembers(db.StaffMembers.AsNoTracking().Where(s => s.StaffId == staffId)).FirstAsync(cancellationToken);

    // Code formatting is client-evaluated in the final projection (same approach as the catalog service).
    private static IQueryable<DoctorListItem> ProjectDoctors(IQueryable<Doctor> source) =>
        source.Select(d => new DoctorListItem(
            d.DoctorId,
            FormatDoctorCode(d.DoctorId),
            d.FullName,
            d.Phone,
            d.SpecialtyId,
            d.Specialty.Name,
            d.BaseSalary,
            d.RevenueShareRate,
            d.AccountId,
            d.Account == null ? null : d.Account.Username,
            d.IsActive,
            d.CreatedAt));

    private static IQueryable<StaffMemberListItem> ProjectStaffMembers(IQueryable<StaffMember> source) =>
        source.Select(s => new StaffMemberListItem(
            s.StaffId,
            FormatStaffCode(s.StaffId),
            s.FullName,
            s.Phone,
            s.Role,
            s.AccountId,
            s.Account == null ? null : s.Account.Username,
            s.Note,
            s.IsActive,
            s.CreatedAt));

    private static string FormatDoctorCode(int id) => $"BS{id:D2}";
    private static string FormatStaffCode(int id) => $"NV{id:D2}";
    private static string FormatSpecialtyCode(int id) => $"CK{id:D2}";

    private static string? CheckLength(string value, int maxLength, string label) =>
        value.Length > maxLength ? $"{label} không được vượt quá {maxLength} ký tự." : null;

    private static string NormalizePhone(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? string.Empty : Regex.Replace(raw.Trim(), @"[\s\-\.]", string.Empty);

    private static bool IsValidVietnamesePhone(string phone) =>
        VnPhoneRegex().IsMatch(phone);

    [GeneratedRegex(@"^0\d{9}$")]
    private static partial Regex VnPhoneRegex();

    #endregion
}
