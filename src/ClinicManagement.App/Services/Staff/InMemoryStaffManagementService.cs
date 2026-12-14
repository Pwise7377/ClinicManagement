using System.Text.RegularExpressions;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Staff;

public sealed partial class InMemoryStaffManagementService : IStaffManagementService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly List<StaffSpecialtyOption> _specialties;
    private readonly List<AccountRecord> _accounts;
    private readonly List<DoctorRecord> _doctors;
    private readonly List<StaffMemberRecord> _staffMembers;
    private int _nextDoctorId;
    private int _nextStaffId;

    public InMemoryStaffManagementService(IAuthorizationService? authorizationService)
    {
        _authorizationService = authorizationService;
        _specialties = CreateSeedSpecialties();
        _accounts = CreateSeedAccounts();
        _doctors = CreateSeedDoctors();
        _staffMembers = CreateSeedStaffMembers();
        _nextDoctorId = _doctors.Max(d => d.DoctorId) + 1;
        _nextStaffId = _staffMembers.Max(s => s.StaffId) + 1;
    }

    public bool IsMockDataSource => true;

    public Task<IReadOnlyList<StaffSpecialtyOption>> GetSpecialtyOptionsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);
        IReadOnlyList<StaffSpecialtyOption> result = _specialties.ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<LinkableAccountOption>> GetLinkableAccountsAsync(
        string requiredRole,
        int? includeAccountId = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var assignedMap = BuildAccountOwnerMap();
        IReadOnlyList<LinkableAccountOption> result = _accounts
            .Where(a => string.Equals(a.Role, requiredRole, StringComparison.Ordinal))
            .Where(a => !assignedMap.ContainsKey(a.AccountId) || (includeAccountId.HasValue && a.AccountId == includeAccountId.Value))
            .OrderBy(a => a.Username, StringComparer.OrdinalIgnoreCase)
            .Select(a => new LinkableAccountOption(
                a.AccountId,
                a.Username,
                a.FullName,
                a.Role,
                a.IsActive,
                assignedMap.TryGetValue(a.AccountId, out var owner) ? owner : null))
            .ToList();

        return Task.FromResult(result);
    }

    public Task<StaffOverviewStats> GetOverviewStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var activeDoctors = _doctors.Where(d => d.IsActive).ToList();
        var activeStaff = _staffMembers.Where(s => s.IsActive).ToList();
        var linkedCount = _doctors.Count(d => d.AccountId.HasValue) + _staffMembers.Count(s => s.AccountId.HasValue);
        var total = _doctors.Count + _staffMembers.Count;

        return Task.FromResult(new StaffOverviewStats(
            TotalDoctors: _doctors.Count,
            ActiveDoctors: activeDoctors.Count,
            TotalStaffMembers: _staffMembers.Count,
            ActiveStaffMembers: activeStaff.Count,
            LinkedAccountsCount: linkedCount,
            UnlinkedPersonnelCount: total - linkedCount,
            TotalActiveDoctorBaseSalary: activeDoctors.Sum(d => d.BaseSalary)));
    }

    public Task<IReadOnlyList<DoctorListItem>> GetDoctorsAsync(
        DoctorQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        IEnumerable<DoctorRecord> filtered = _doctors;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(d =>
            {
                var username = FindUsername(d.AccountId);
                return d.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || d.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || d.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(username) && username.Contains(term, StringComparison.OrdinalIgnoreCase));
            });
        }

        if (query.SpecialtyId.HasValue && query.SpecialtyId.Value > 0)
        {
            filtered = filtered.Where(d => d.SpecialtyId == query.SpecialtyId.Value);
        }

        if (query.IsActiveFilter.HasValue)
        {
            filtered = filtered.Where(d => d.IsActive == query.IsActiveFilter.Value);
        }

        IReadOnlyList<DoctorListItem> result = filtered
            .OrderByDescending(d => d.IsActive)
            .ThenBy(d => d.DoctorId)
            .Select(ToDoctorItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<StaffOperationResult<DoctorListItem>> SaveDoctorAsync(
        DoctorSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = NormalizePhone(request.Phone);

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Vui lòng nhập họ tên bác sĩ."));
        }

        if (!IsValidVietnamesePhone(phone))
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Số điện thoại không hợp lệ (cần 10 chữ số bắt đầu bằng 0)."));
        }

        if (_specialties.All(s => s.SpecialtyId != request.SpecialtyId))
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Vui lòng chọn chuyên khoa hợp lệ (BR-04)."));
        }

        if (request.BaseSalary < 0)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Lương cứng không được là số âm."));
        }

        if (request.RevenueShareRate < 0 || request.RevenueShareRate > 100)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Tỷ lệ chia doanh thu phải nằm trong khoảng 0% – 100%."));
        }

        var accountValidation = ValidateAccountAssignment(request.AccountId, AccountRoles.Doctor, doctorId: request.DoctorId, staffId: null);
        if (accountValidation is not null)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure(accountValidation));
        }

        if (request.DoctorId.HasValue)
        {
            var existing = _doctors.FirstOrDefault(d => d.DoctorId == request.DoctorId.Value);
            if (existing is null)
            {
                return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Không tìm thấy hồ sơ bác sĩ cần cập nhật."));
            }

            existing.FullName = fullName;
            existing.Phone = phone;
            existing.SpecialtyId = request.SpecialtyId;
            existing.BaseSalary = request.BaseSalary;
            existing.RevenueShareRate = request.RevenueShareRate;
            existing.AccountId = request.AccountId;
            existing.IsActive = request.IsActive;
            SyncAccountStatus(existing.AccountId, existing.IsActive);

            return Task.FromResult(StaffOperationResult<DoctorListItem>.Success(
                $"Đã cập nhật hồ sơ bác sĩ {existing.Code} — {existing.FullName}.",
                ToDoctorItem(existing)));
        }

        var newId = _nextDoctorId++;
        var created = new DoctorRecord
        {
            DoctorId = newId,
            Code = $"BS{newId:D2}",
            FullName = fullName,
            Phone = phone,
            SpecialtyId = request.SpecialtyId,
            BaseSalary = request.BaseSalary,
            RevenueShareRate = request.RevenueShareRate,
            AccountId = request.AccountId,
            IsActive = request.IsActive,
            JoinedAt = DateTime.Today
        };
        _doctors.Add(created);
        SyncAccountStatus(created.AccountId, created.IsActive);

        return Task.FromResult(StaffOperationResult<DoctorListItem>.Success(
            $"Đã thêm bác sĩ mới {created.Code} — {created.FullName}.",
            ToDoctorItem(created)));
    }

    public Task<StaffOperationResult<DoctorListItem>> ToggleDoctorStatusAsync(
        int doctorId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var existing = _doctors.FirstOrDefault(d => d.DoctorId == doctorId);
        if (existing is null)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Không tìm thấy hồ sơ bác sĩ."));
        }

        existing.IsActive = !existing.IsActive;
        SyncAccountStatus(existing.AccountId, existing.IsActive);
        var verb = existing.IsActive ? "mở khóa hoạt động" : "khóa";
        return Task.FromResult(StaffOperationResult<DoctorListItem>.Success(
            $"Đã {verb} bác sĩ {existing.Code} — {existing.FullName}.",
            ToDoctorItem(existing)));
    }

    public Task<StaffOperationResult<DoctorListItem>> LinkDoctorAccountAsync(
        int doctorId,
        int? accountId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var existing = _doctors.FirstOrDefault(d => d.DoctorId == doctorId);
        if (existing is null)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure("Không tìm thấy hồ sơ bác sĩ."));
        }

        var validation = ValidateAccountAssignment(accountId, AccountRoles.Doctor, doctorId: doctorId, staffId: null);
        if (validation is not null)
        {
            return Task.FromResult(StaffOperationResult<DoctorListItem>.Failure(validation));
        }

        existing.AccountId = accountId;
        var message = accountId.HasValue
            ? $"Đã gắn tài khoản @{FindUsername(accountId)} cho {existing.FullName}."
            : $"Đã gỡ liên kết tài khoản đăng nhập của {existing.FullName}.";

        return Task.FromResult(StaffOperationResult<DoctorListItem>.Success(message, ToDoctorItem(existing)));
    }

    public Task<IReadOnlyList<StaffMemberListItem>> GetStaffMembersAsync(
        StaffMemberQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        IEnumerable<StaffMemberRecord> filtered = _staffMembers;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(s =>
            {
                var username = FindUsername(s.AccountId);
                return s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(username) && username.Contains(term, StringComparison.OrdinalIgnoreCase));
            });
        }

        if (!string.IsNullOrWhiteSpace(query.RoleFilter))
        {
            filtered = filtered.Where(s => string.Equals(s.Role, query.RoleFilter, StringComparison.Ordinal));
        }

        if (query.IsActiveFilter.HasValue)
        {
            filtered = filtered.Where(s => s.IsActive == query.IsActiveFilter.Value);
        }

        IReadOnlyList<StaffMemberListItem> result = filtered
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.StaffId)
            .Select(ToStaffItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<StaffOperationResult<StaffMemberListItem>> SaveStaffMemberAsync(
        StaffMemberSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = NormalizePhone(request.Phone);

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Vui lòng nhập họ tên nhân viên."));
        }

        if (!IsValidVietnamesePhone(phone))
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Số điện thoại không hợp lệ (cần 10 chữ số bắt đầu bằng 0)."));
        }

        if (request.Role is not (AccountRoles.Receptionist or AccountRoles.Admin))
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Vai trò nhân viên phải là Lễ tân hoặc Quản trị viên."));
        }

        var accountValidation = ValidateAccountAssignment(request.AccountId, request.Role, doctorId: null, staffId: request.StaffId);
        if (accountValidation is not null)
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure(accountValidation));
        }

        if (request.StaffId.HasValue)
        {
            var existing = _staffMembers.FirstOrDefault(s => s.StaffId == request.StaffId.Value);
            if (existing is null)
            {
                return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Không tìm thấy hồ sơ nhân viên cần cập nhật."));
            }

            existing.FullName = fullName;
            existing.Phone = phone;
            existing.Role = request.Role;
            existing.AccountId = request.AccountId;
            existing.Note = request.Note?.Trim() ?? string.Empty;
            existing.IsActive = request.IsActive;
            SyncAccountStatus(existing.AccountId, existing.IsActive);

            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Success(
                $"Đã cập nhật nhân viên {existing.Code} — {existing.FullName}.",
                ToStaffItem(existing)));
        }

        var newId = _nextStaffId++;
        var created = new StaffMemberRecord
        {
            StaffId = newId,
            Code = $"NV{newId:D2}",
            FullName = fullName,
            Phone = phone,
            Role = request.Role,
            AccountId = request.AccountId,
            Note = request.Note?.Trim() ?? string.Empty,
            IsActive = request.IsActive,
            CreatedAt = DateTime.Today
        };
        _staffMembers.Add(created);
        SyncAccountStatus(created.AccountId, created.IsActive);

        return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Success(
            $"Đã thêm nhân viên mới {created.Code} — {created.FullName}.",
            ToStaffItem(created)));
    }

    public Task<StaffOperationResult<StaffMemberListItem>> ToggleStaffMemberStatusAsync(
        int staffId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var existing = _staffMembers.FirstOrDefault(s => s.StaffId == staffId);
        if (existing is null)
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Không tìm thấy hồ sơ nhân viên."));
        }

        existing.IsActive = !existing.IsActive;
        SyncAccountStatus(existing.AccountId, existing.IsActive);
        var verb = existing.IsActive ? "mở khóa hoạt động" : "khóa";
        return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Success(
            $"Đã {verb} nhân viên {existing.Code} — {existing.FullName}.",
            ToStaffItem(existing)));
    }

    public Task<StaffOperationResult<StaffMemberListItem>> LinkStaffAccountAsync(
        int staffId,
        int? accountId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageStaff);

        var existing = _staffMembers.FirstOrDefault(s => s.StaffId == staffId);
        if (existing is null)
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure("Không tìm thấy hồ sơ nhân viên."));
        }

        var validation = ValidateAccountAssignment(accountId, existing.Role, doctorId: null, staffId: staffId);
        if (validation is not null)
        {
            return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Failure(validation));
        }

        existing.AccountId = accountId;
        var message = accountId.HasValue
            ? $"Đã gắn tài khoản @{FindUsername(accountId)} cho {existing.FullName}."
            : $"Đã gỡ liên kết tài khoản đăng nhập của {existing.FullName}.";

        return Task.FromResult(StaffOperationResult<StaffMemberListItem>.Success(message, ToStaffItem(existing)));
    }

    private string? ValidateAccountAssignment(int? accountId, string expectedRole, int? doctorId, int? staffId)
    {
        if (!accountId.HasValue)
        {
            return null;
        }

        var account = _accounts.FirstOrDefault(a => a.AccountId == accountId.Value);
        if (account is null)
        {
            return "Tài khoản đăng nhập được chọn không tồn tại.";
        }

        if (!string.Equals(account.Role, expectedRole, StringComparison.Ordinal))
        {
            return $"Tài khoản @{account.Username} không khớp vai trò yêu cầu ({expectedRole}).";
        }

        var otherDoctor = _doctors.FirstOrDefault(d => d.AccountId == accountId.Value && (!doctorId.HasValue || d.DoctorId != doctorId.Value));
        if (otherDoctor is not null)
        {
            return $"Tài khoản @{account.Username} đã được gắn cho {otherDoctor.FullName}.";
        }

        var otherStaff = _staffMembers.FirstOrDefault(s => s.AccountId == accountId.Value && (!staffId.HasValue || s.StaffId != staffId.Value));
        if (otherStaff is not null)
        {
            return $"Tài khoản @{account.Username} đã được gắn cho {otherStaff.FullName}.";
        }

        return null;
    }

    private Dictionary<int, string> BuildAccountOwnerMap()
    {
        var map = new Dictionary<int, string>();
        foreach (var d in _doctors)
        {
            if (d.AccountId.HasValue)
            {
                map[d.AccountId.Value] = $"{d.Code} — {d.FullName}";
            }
        }

        foreach (var s in _staffMembers)
        {
            if (s.AccountId.HasValue)
            {
                map[s.AccountId.Value] = $"{s.Code} — {s.FullName}";
            }
        }

        return map;
    }

    private void SyncAccountStatus(int? accountId, bool isActive)
    {
        if (!accountId.HasValue)
        {
            return;
        }

        var account = _accounts.FirstOrDefault(a => a.AccountId == accountId.Value);
        if (account is not null)
        {
            account.IsActive = isActive;
        }
    }

    private string? FindUsername(int? accountId) =>
        accountId.HasValue
            ? _accounts.FirstOrDefault(a => a.AccountId == accountId.Value)?.Username
            : null;

    private DoctorListItem ToDoctorItem(DoctorRecord d)
    {
        var specialty = _specialties.FirstOrDefault(s => s.SpecialtyId == d.SpecialtyId);
        return new DoctorListItem(
            d.DoctorId,
            d.Code,
            d.FullName,
            d.Phone,
            d.SpecialtyId,
            specialty?.Name ?? "Chưa phân khoa",
            d.BaseSalary,
            d.RevenueShareRate,
            d.AccountId,
            FindUsername(d.AccountId),
            d.IsActive,
            d.JoinedAt);
    }

    private StaffMemberListItem ToStaffItem(StaffMemberRecord s) => new(
        s.StaffId,
        s.Code,
        s.FullName,
        s.Phone,
        s.Role,
        s.AccountId,
        FindUsername(s.AccountId),
        s.Note,
        s.IsActive,
        s.CreatedAt);

    private static string NormalizePhone(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? string.Empty : Regex.Replace(raw.Trim(), @"[\s\-\.]", string.Empty);

    private static bool IsValidVietnamesePhone(string phone) =>
        VnPhoneRegex().IsMatch(phone);

    [GeneratedRegex(@"^0\d{9}$")]
    private static partial Regex VnPhoneRegex();

    private static List<StaffSpecialtyOption> CreateSeedSpecialties() =>
    [
        new(1, "CK01", "Nội tổng quát"),
        new(2, "CK02", "Tai Mũi Họng"),
        new(3, "CK03", "Tim mạch"),
        new(4, "CK04", "Nhi khoa"),
        new(5, "CK05", "Mắt"),
        new(6, "CK06", "Răng - Hàm - Mặt")
    ];

    private static List<AccountRecord> CreateSeedAccounts() =>
    [
        new(1, "admin", "Nguyễn Quản Trị", AccountRoles.Admin, true),
        new(2, "doctor", "BS. Nguyễn Văn An", AccountRoles.Doctor, true),
        new(3, "bs.mai", "BS. Lê Thị Mai", AccountRoles.Doctor, true),
        new(4, "bs.khanh", "BS. Lê Quốc Khánh", AccountRoles.Doctor, true),
        new(5, "bs.chau", "BS. Trần Minh Châu", AccountRoles.Doctor, true),
        new(6, "bs.nam", "BS. Võ Hoàng Nam", AccountRoles.Doctor, true),
        new(7, "bs.trang", "BS. Phạm Thu Trang", AccountRoles.Doctor, true),
        new(8, "bs.duy", "BS. Huỳnh Gia Duy", AccountRoles.Doctor, true),
        new(9, "receptionist", "Trần Thị Bình", AccountRoles.Receptionist, true),
        new(10, "lt.huong", "Lê Mỹ Hương", AccountRoles.Receptionist, true),
        new(11, "lt.phuc", "Đoàn Thanh Phúc", AccountRoles.Receptionist, true),
        new(12, "lt.ngan", "Phạm Bảo Ngân", AccountRoles.Receptionist, true),
        new(13, "admin.ops", "Vũ Hoàng Minh", AccountRoles.Admin, true)
    ];

    private static List<DoctorRecord> CreateSeedDoctors() =>
    [
        new()
        {
            DoctorId = 1, Code = "BS01", FullName = "BS. Nguyễn Văn An", Phone = "0903111222",
            SpecialtyId = 1, BaseSalary = 22_000_000m, RevenueShareRate = 18m, AccountId = 2,
            IsActive = true, JoinedAt = new DateTime(2024, 3, 15)
        },
        new()
        {
            DoctorId = 2, Code = "BS02", FullName = "BS. Lê Thị Mai", Phone = "0912333444",
            SpecialtyId = 2, BaseSalary = 20_000_000m, RevenueShareRate = 15m, AccountId = 3,
            IsActive = true, JoinedAt = new DateTime(2024, 5, 10)
        },
        new()
        {
            DoctorId = 3, Code = "BS03", FullName = "BS. Lê Quốc Khánh", Phone = "0988555666",
            SpecialtyId = 3, BaseSalary = 25_000_000m, RevenueShareRate = 20m, AccountId = 4,
            IsActive = true, JoinedAt = new DateTime(2024, 6, 1)
        },
        new()
        {
            DoctorId = 4, Code = "BS04", FullName = "BS. Trần Minh Châu", Phone = "0934777888",
            SpecialtyId = 4, BaseSalary = 19_000_000m, RevenueShareRate = 15m, AccountId = 5,
            IsActive = true, JoinedAt = new DateTime(2025, 1, 8)
        },
        new()
        {
            DoctorId = 5, Code = "BS05", FullName = "BS. Võ Hoàng Nam", Phone = "0977222333",
            SpecialtyId = 5, BaseSalary = 18_500_000m, RevenueShareRate = 15m, AccountId = null,
            IsActive = true, JoinedAt = new DateTime(2025, 8, 20)
        },
        new()
        {
            DoctorId = 6, Code = "BS06", FullName = "BS. Phạm Thu Trang", Phone = "0909444555",
            SpecialtyId = 6, BaseSalary = 21_000_000m, RevenueShareRate = 18m, AccountId = 7,
            IsActive = false, JoinedAt = new DateTime(2024, 9, 12)
        }
    ];

    private static List<StaffMemberRecord> CreateSeedStaffMembers() =>
    [
        new()
        {
            StaffId = 1, Code = "NV01", FullName = "Trần Thị Bình", Phone = "0901222333",
            Role = AccountRoles.Receptionist, AccountId = 9, Note = "Trưởng quầy tiếp đón — phụ trách thu ngân ca sáng",
            IsActive = true, CreatedAt = new DateTime(2024, 2, 1)
        },
        new()
        {
            StaffId = 2, Code = "NV02", FullName = "Lê Mỹ Hương", Phone = "0918666777",
            Role = AccountRoles.Receptionist, AccountId = 10, Note = "Điều phối lịch hẹn, nhắc lịch tái khám bệnh nhân",
            IsActive = true, CreatedAt = new DateTime(2024, 7, 15)
        },
        new()
        {
            StaffId = 3, Code = "NV03", FullName = "Đoàn Thanh Phúc", Phone = "0939888999",
            Role = AccountRoles.Receptionist, AccountId = null, Note = "Lễ tân mới thử việc — chờ gắn tài khoản đăng nhập",
            IsActive = true, CreatedAt = new DateTime(2026, 11, 20)
        },
        new()
        {
            StaffId = 4, Code = "NV04", FullName = "Nguyễn Quản Trị", Phone = "0908000111",
            Role = AccountRoles.Admin, AccountId = 1, Note = "Quản trị hệ thống và cấu hình danh mục phòng khám",
            IsActive = true, CreatedAt = new DateTime(2024, 1, 5)
        }
    ];

    private sealed class AccountRecord(int accountId, string username, string fullName, string role, bool isActive)
    {
        public int AccountId { get; } = accountId;
        public string Username { get; } = username;
        public string FullName { get; } = fullName;
        public string Role { get; } = role;
        public bool IsActive { get; set; } = isActive;
    }

    private sealed class DoctorRecord
    {
        public int DoctorId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public int SpecialtyId { get; set; }
        public decimal BaseSalary { get; set; }
        public decimal RevenueShareRate { get; set; }
        public int? AccountId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime JoinedAt { get; set; }
    }

    private sealed class StaffMemberRecord
    {
        public int StaffId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Role { get; set; } = AccountRoles.Receptionist;
        public int? AccountId { get; set; }
        public string Note { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
    }
}
