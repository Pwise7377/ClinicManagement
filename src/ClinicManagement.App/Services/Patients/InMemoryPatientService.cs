using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Patients;

/// <summary>
/// In-memory UI data source for the Patients screens until PMP's EF Core PatientService is integrated.
/// </summary>
public sealed class InMemoryPatientService : IPatientService
{
    private const int FollowUpHorizonDays = 7;

    private readonly IAuthorizationService? _authorizationService;
    private readonly object _sync = new();
    private readonly List<PatientTierOption> _tiers;
    private readonly List<InsuranceLevelOption> _insuranceLevels;
    private readonly List<PatientRecord> _records;
    private int _nextId;

    public InMemoryPatientService(IAuthorizationService? authorizationService)
    {
        _authorizationService = authorizationService;

        _tiers =
        [
            new PatientTierOption(1, "Thường", 0m),
            new PatientTierOption(2, "VIP", 5m),
            new PatientTierOption(3, "VVIP", 10m)
        ];

        _insuranceLevels =
        [
            new InsuranceLevelOption(1, "Hạng A", 100m),
            new InsuranceLevelOption(2, "Hạng B", 80m),
            new InsuranceLevelOption(3, "Hạng C", 50m)
        ];

        _records = CreateSamplePatients();
        _nextId = _records.Count + 1;
    }

    public bool IsMockDataSource => true;

    public Task<PatientLookups> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        return Task.FromResult(new PatientLookups(_tiers.ToList(), _insuranceLevels.ToList()));
    }

    public Task<PatientOverviewStats> GetOverviewStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        var today = DateOnly.FromDateTime(DateTime.Today);

        lock (_sync)
        {
            var active = _records.Where(r => !r.IsDeleted).ToList();
            var followUpDue = active.Count(r => IsFollowUpDue(r, today));
            return Task.FromResult(new PatientOverviewStats(active.Count, followUpDue));
        }
    }

    public Task<PagedResult<PatientListItem>> SearchAsync(
        PatientQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        ArgumentNullException.ThrowIfNull(query);

        var pageSize = Math.Clamp(query.PageSize, 1, 50);
        var requestedPage = Math.Max(1, query.PageNumber);

        lock (_sync)
        {
            var ordered = ApplyFilters(query);

            var totalCount = ordered.Count;
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / pageSize);
            var safePage = Math.Min(requestedPage, totalPages);

            var pageItems = ordered
                .Skip((safePage - 1) * pageSize)
                .Take(pageSize)
                .Select(ToListItem)
                .ToList();

            return Task.FromResult(new PagedResult<PatientListItem>(pageItems, totalCount, safePage, pageSize));
        }
    }

    public Task<IReadOnlyList<PatientListItem>> ExportAsync(
        PatientQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        ArgumentNullException.ThrowIfNull(query);

        lock (_sync)
        {
            IReadOnlyList<PatientListItem> items = ApplyFilters(query)
                .Select(ToListItem)
                .ToList();
            return Task.FromResult(items);
        }
    }

    public Task<PatientListItem?> GetByIdAsync(int patientId, CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.PatientId == patientId && !r.IsDeleted);
            return Task.FromResult(record is null ? null : ToListItem(record));
        }
    }

    public Task<OperationResult> SaveAsync(
        PatientSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManagePatients);
        ArgumentNullException.ThrowIfNull(request);

        var fullName = request.FullName?.Trim() ?? string.Empty;
        var gender = request.Gender?.Trim() ?? string.Empty;
        var phone = (request.Phone ?? string.Empty).Trim().Replace(".", string.Empty).Replace(" ", string.Empty);
        var address = request.Address?.Trim() ?? string.Empty;
        var cardNumber = string.IsNullOrWhiteSpace(request.InsuranceCardNumber)
            ? null
            : request.InsuranceCardNumber.Trim().Replace(" ", string.Empty).ToUpperInvariant();

        if (fullName.Length == 0 || fullName.Length > 100)
        {
            return Task.FromResult(OperationResult.Failure("Họ và tên không được để trống và tối đa 100 ký tự."));
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (request.DateOfBirth > today || request.DateOfBirth.Year < 1900)
        {
            return Task.FromResult(OperationResult.Failure("Ngày sinh không hợp lệ (không được ở tương lai)."));
        }

        if (gender is not ("Nam" or "Nữ" or "Khác"))
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng chọn giới tính hợp lệ."));
        }

        if (phone.Length < 9 || phone.Length > 15 || !phone.All(char.IsAsciiDigit))
        {
            return Task.FromResult(OperationResult.Failure("Số điện thoại phải gồm 9 đến 15 chữ số."));
        }

        if (address.Length == 0 || address.Length > 200)
        {
            return Task.FromResult(OperationResult.Failure("Địa chỉ không được để trống và tối đa 200 ký tự."));
        }

        var tier = _tiers.FirstOrDefault(t => t.TierId == request.TierId);
        if (tier is null)
        {
            return Task.FromResult(OperationResult.Failure("Hạng khách hàng không hợp lệ."));
        }

        if (cardNumber is not null)
        {
            if (cardNumber.Length < 10 || cardNumber.Length > 15 || !cardNumber.All(char.IsAsciiLetterOrDigit))
            {
                return Task.FromResult(OperationResult.Failure("Mã thẻ BHYT phải gồm 10 đến 15 ký tự chữ hoặc số."));
            }

            if (!request.InsuranceLevelId.HasValue || _insuranceLevels.All(l => l.LevelId != request.InsuranceLevelId.Value))
            {
                return Task.FromResult(OperationResult.Failure("Vui lòng chọn mức hưởng BHYT hợp lệ."));
            }

            if (!request.InsuranceExpiryDate.HasValue)
            {
                return Task.FromResult(OperationResult.Failure("Vui lòng nhập hạn sử dụng thẻ BHYT."));
            }
        }

        var cleanedAllergies = (request.Allergies ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.ActiveIngredient))
            .Select(a => new PatientAllergyInput(
                a.ActiveIngredient.Trim(),
                (a.Note ?? string.Empty).Trim()))
            .ToList();

        var updatedBy = string.IsNullOrWhiteSpace(request.UpdatedBy)
            ? "Nhân viên tiếp đón"
            : request.UpdatedBy.Trim();

        lock (_sync)
        {
            if (cardNumber is not null &&
                _records.Any(r => !r.IsDeleted &&
                                  r.PatientId != request.PatientId &&
                                  string.Equals(r.InsuranceCardNumber, cardNumber, StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult(OperationResult.Failure("Mã thẻ BHYT đã thuộc về một bệnh nhân khác."));
            }

            var canEditTier = _authorizationService is null ||
                              _authorizationService.HasPermission(ClinicPermission.ManagePatientTiers);

            if (request.PatientId is null)
            {
                var effectiveTierId = canEditTier ? tier.TierId : 1;
                var now = DateTime.Now;
                var created = new PatientRecord
                {
                    PatientId = _nextId++,
                    FullName = fullName,
                    DateOfBirth = request.DateOfBirth,
                    Gender = gender,
                    Phone = phone,
                    Address = address,
                    TierId = effectiveTierId,
                    VisitCount = 0,
                    InsuranceCardNumber = cardNumber,
                    InsuranceLevelId = cardNumber is null ? null : request.InsuranceLevelId,
                    InsuranceExpiryDate = cardNumber is null ? null : request.InsuranceExpiryDate,
                    Allergies = cleanedAllergies,
                    RecentVisits = [],
                    CreatedAt = now,
                    LastUpdatedAt = now,
                    LastUpdatedBy = updatedBy
                };

                _records.Add(created);
                return Task.FromResult(OperationResult.Success(
                    $"Đã thêm bệnh nhân \"{created.FullName}\" ({FormatCode(created.PatientId)})."));
            }

            var existing = _records.FirstOrDefault(r => r.PatientId == request.PatientId.Value && !r.IsDeleted);
            if (existing is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy hồ sơ bệnh nhân cần cập nhật."));
            }

            existing.FullName = fullName;
            existing.DateOfBirth = request.DateOfBirth;
            existing.Gender = gender;
            existing.Phone = phone;
            existing.Address = address;
            if (canEditTier)
            {
                existing.TierId = tier.TierId;
            }

            existing.InsuranceCardNumber = cardNumber;
            existing.InsuranceLevelId = cardNumber is null ? null : request.InsuranceLevelId;
            existing.InsuranceExpiryDate = cardNumber is null ? null : request.InsuranceExpiryDate;
            existing.Allergies = cleanedAllergies;
            existing.LastUpdatedAt = DateTime.Now;
            existing.LastUpdatedBy = updatedBy;

            return Task.FromResult(OperationResult.Success(
                $"Đã lưu thay đổi hồ sơ bệnh nhân \"{existing.FullName}\" ({FormatCode(existing.PatientId)})."));
        }
    }

    public Task<OperationResult> SoftDeleteAsync(int patientId, CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManagePatients);

        lock (_sync)
        {
            var existing = _records.FirstOrDefault(r => r.PatientId == patientId && !r.IsDeleted);
            if (existing is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy bệnh nhân."));
            }

            existing.IsDeleted = true;
            return Task.FromResult(OperationResult.Success(
                $"Đã ẩn hồ sơ bệnh nhân \"{existing.FullName}\" ({FormatCode(existing.PatientId)})."));
        }
    }

    private List<PatientRecord> ApplyFilters(PatientQuery query)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        IEnumerable<PatientRecord> filtered = _records.Where(r => !r.IsDeleted);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var keyword = query.SearchTerm.Trim();
            var digitsOnly = keyword.Replace(".", string.Empty).Replace(" ", string.Empty);
            filtered = filtered.Where(r =>
                FormatCode(r.PatientId).Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                r.FullName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                r.Phone.Contains(digitsOnly, StringComparison.OrdinalIgnoreCase) ||
                (r.InsuranceCardNumber?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (query.TierId.HasValue)
        {
            filtered = filtered.Where(r => r.TierId == query.TierId.Value);
        }

        if (query.IsReturning.HasValue)
        {
            filtered = filtered.Where(r => (r.VisitCount > 0) == query.IsReturning.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Gender))
        {
            filtered = filtered.Where(r => string.Equals(r.Gender, query.Gender, StringComparison.Ordinal));
        }

        if (query.BirthYearFrom.HasValue)
        {
            filtered = filtered.Where(r => r.DateOfBirth.Year >= query.BirthYearFrom.Value);
        }

        if (query.BirthYearTo.HasValue)
        {
            filtered = filtered.Where(r => r.DateOfBirth.Year <= query.BirthYearTo.Value);
        }

        if (query.OnlyFollowUpDue)
        {
            filtered = filtered.Where(r => IsFollowUpDue(r, today));
        }

        return filtered
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.PatientId)
            .ToList();
    }

    private static bool IsFollowUpDue(PatientRecord record, DateOnly today)
    {
        var next = GetNextFollowUpDate(record);
        return next.HasValue && next.Value <= today.AddDays(FollowUpHorizonDays) && next.Value >= today.AddDays(-7);
    }

    private static DateOnly? GetLastVisitDate(PatientRecord record) =>
        record.RecentVisits.Count == 0 ? null : record.RecentVisits.Max(v => v.VisitDate);

    private static DateOnly? GetNextFollowUpDate(PatientRecord record)
    {
        var latestVisit = record.RecentVisits
            .OrderByDescending(v => v.VisitDate)
            .FirstOrDefault();
        return latestVisit?.FollowUpDate;
    }

    private PatientListItem ToListItem(PatientRecord r)
    {
        var tier = _tiers.First(t => t.TierId == r.TierId);
        var level = r.InsuranceLevelId.HasValue
            ? _insuranceLevels.FirstOrDefault(l => l.LevelId == r.InsuranceLevelId.Value)
            : null;

        var orderedVisits = r.RecentVisits
            .OrderByDescending(v => v.VisitDate)
            .ToList();

        return new PatientListItem(
            r.PatientId,
            FormatCode(r.PatientId),
            r.FullName,
            r.DateOfBirth,
            r.Gender,
            r.Phone,
            r.Address,
            tier.TierId,
            tier.Name,
            tier.DiscountPercent,
            r.VisitCount > 0,
            r.VisitCount,
            r.InsuranceCardNumber,
            level?.LevelId,
            level?.Name,
            level?.CoveragePercent,
            r.InsuranceExpiryDate,
            r.Allergies.ToList(),
            r.CreatedAt,
            GetLastVisitDate(r),
            GetNextFollowUpDate(r),
            orderedVisits,
            r.LastUpdatedAt,
            r.LastUpdatedBy);
    }

    private static string FormatCode(int id) => $"BN{id:D4}";

    private static List<PatientRecord> CreateSamplePatients()
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var nextYear = today.AddMonths(10);
        var expired = today.AddMonths(-2);

        return
        [
            new PatientRecord
            {
                PatientId = 1, FullName = "Nguyễn Minh Quân", DateOfBirth = new DateOnly(1992, 5, 14),
                Gender = "Nam", Phone = "0912345678", Address = "128 Nguyễn Thị Minh Khai, Quận 3, TP.HCM",
                TierId = 2, VisitCount = 4, InsuranceCardNumber = "DN4791234567890", InsuranceLevelId = 2,
                InsuranceExpiryDate = nextYear,
                Allergies =
                [
                    new PatientAllergyInput("Penicillin", "Nổi mẩn đỏ nhẹ, nhóm Beta-lactam"),
                    new PatientAllergyInput("NSAID (Aspirin, Ibuprofen)", "Đau thượng vị nhẹ")
                ],
                RecentVisits =
                [
                    new PatientVisitSummary(101, today, "BS. Nguyễn Văn An", "Nội tổng quát", today.AddDays(5)),
                    new PatientVisitSummary(96, today.AddDays(-35), "BS. Nguyễn Văn An", "Nội tổng quát", today),
                    new PatientVisitSummary(82, today.AddDays(-94), "BS. Trần Minh Châu", "Tai Mũi Họng", null),
                    new PatientVisitSummary(65, today.AddDays(-180), "BS. Lê Quốc Khánh", "Tim mạch", today.AddDays(-166))
                ],
                CreatedAt = now.AddDays(-1),
                LastUpdatedAt = now.AddHours(-2),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 2, FullName = "Trần Thị Thu Hà", DateOfBirth = new DateOnly(1987, 11, 22),
                Gender = "Nữ", Phone = "0987654321", Address = "45 Võ Văn Ngân, TP. Thủ Đức, TP.HCM",
                TierId = 3, VisitCount = 9, InsuranceCardNumber = "GD4799876543210", InsuranceLevelId = 1,
                InsuranceExpiryDate = nextYear,
                Allergies = [],
                RecentVisits =
                [
                    new PatientVisitSummary(102, today, "BS. Lê Quốc Khánh", "Tim mạch", today.AddDays(3)),
                    new PatientVisitSummary(89, today.AddDays(-28), "BS. Lê Quốc Khánh", "Tim mạch", today),
                    new PatientVisitSummary(73, today.AddDays(-70), "BS. Nguyễn Văn An", "Nội tổng quát", null)
                ],
                CreatedAt = now.AddDays(-2),
                LastUpdatedAt = now.AddHours(-3),
                LastUpdatedBy = "Quản trị viên hệ thống"
            },
            new PatientRecord
            {
                PatientId = 3, FullName = "Lê Hoàng Phúc", DateOfBirth = new DateOnly(2001, 3, 8),
                Gender = "Nam", Phone = "0903112233", Address = "19 Lý Thường Kiệt, Quận 10, TP.HCM",
                TierId = 1, VisitCount = 0, InsuranceCardNumber = null,
                Allergies = [],
                RecentVisits = [],
                CreatedAt = now.AddDays(-3),
                LastUpdatedAt = now.AddDays(-1),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 4, FullName = "Phạm Ngọc Mai", DateOfBirth = new DateOnly(1995, 8, 30),
                Gender = "Nữ", Phone = "0934556677", Address = "72 Phan Xích Long, Phú Nhuận, TP.HCM",
                TierId = 2, VisitCount = 3, InsuranceCardNumber = "HS4790011223344", InsuranceLevelId = 2,
                InsuranceExpiryDate = expired,
                Allergies = [new PatientAllergyInput("Aspirin", "Khó thở nhẹ, co thắt phế quản")],
                RecentVisits =
                [
                    new PatientVisitSummary(103, today.AddDays(-14), "BS. Võ Hoàng Nam", "Mắt", today),
                    new PatientVisitSummary(78, today.AddDays(-62), "BS. Võ Hoàng Nam", "Mắt", today.AddDays(-48)),
                    new PatientVisitSummary(54, today.AddDays(-140), "BS. Nguyễn Văn An", "Nội tổng quát", null)
                ],
                CreatedAt = now.AddDays(-4),
                LastUpdatedAt = now.AddDays(-2),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 5, FullName = "Võ Thanh Tùng", DateOfBirth = new DateOnly(1979, 1, 19),
                Gender = "Nam", Phone = "0978223344", Address = "310 Cách Mạng Tháng 8, Quận 3, TP.HCM",
                TierId = 1, VisitCount = 2, InsuranceCardNumber = "TE1795566778899", InsuranceLevelId = 3,
                InsuranceExpiryDate = nextYear,
                Allergies = [],
                RecentVisits =
                [
                    new PatientVisitSummary(91, today.AddDays(-22), "BS. Nguyễn Văn An", "Nội tổng quát", today.AddDays(18)),
                    new PatientVisitSummary(61, today.AddDays(-110), "BS. Phạm Thu Trang", "Răng-Hàm-Mặt", null)
                ],
                CreatedAt = now.AddDays(-5),
                LastUpdatedAt = now.AddDays(-5),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 6, FullName = "Đỗ Khánh Linh", DateOfBirth = new DateOnly(2004, 9, 12),
                Gender = "Nữ", Phone = "0909887766", Address = "14 Nguyễn Huệ, Quận 1, TP.HCM",
                TierId = 1, VisitCount = 0, InsuranceCardNumber = null,
                Allergies = [],
                RecentVisits = [],
                CreatedAt = now.AddDays(-6),
                LastUpdatedAt = now.AddDays(-6),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 7, FullName = "Bùi Quốc Bảo", DateOfBirth = new DateOnly(1983, 6, 4),
                Gender = "Nam", Phone = "0918776655", Address = "88 Hoàng Diệu 2, TP. Thủ Đức, TP.HCM",
                TierId = 2, VisitCount = 6, InsuranceCardNumber = "DN4793344556677", InsuranceLevelId = 2,
                InsuranceExpiryDate = nextYear,
                Allergies = [new PatientAllergyInput("Amoxicillin", "Ngứa da, nổi ban nhẹ")],
                RecentVisits =
                [
                    new PatientVisitSummary(98, today.AddDays(-10), "BS. Nguyễn Văn An", "Nội tổng quát", today.AddDays(2)),
                    new PatientVisitSummary(81, today.AddDays(-45), "BS. Lê Quốc Khánh", "Tim mạch", today.AddDays(-15)),
                    new PatientVisitSummary(59, today.AddDays(-120), "BS. Nguyễn Văn An", "Nội tổng quát", null)
                ],
                CreatedAt = now.AddDays(-7),
                LastUpdatedAt = now.AddDays(-3),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 8, FullName = "Hoàng Mỹ Duyên", DateOfBirth = new DateOnly(1998, 12, 2),
                Gender = "Nữ", Phone = "0961239876", Address = "52 Lê Văn Sỹ, Tân Bình, TP.HCM",
                TierId = 1, VisitCount = 1, InsuranceCardNumber = null,
                Allergies = [],
                RecentVisits =
                [
                    new PatientVisitSummary(87, today.AddDays(-40), "BS. Phạm Thu Trang", "Răng-Hàm-Mặt", null)
                ],
                CreatedAt = now.AddDays(-8),
                LastUpdatedAt = now.AddDays(-8),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            },
            new PatientRecord
            {
                PatientId = 9, FullName = "Đặng Gia Huy", DateOfBirth = new DateOnly(1990, 4, 27),
                Gender = "Nam", Phone = "0932119988", Address = "205 Điện Biên Phủ, Bình Thạnh, TP.HCM",
                TierId = 3, VisitCount = 11, InsuranceCardNumber = "CC1798899001122", InsuranceLevelId = 1,
                InsuranceExpiryDate = nextYear,
                Allergies = [],
                RecentVisits =
                [
                    new PatientVisitSummary(95, today.AddDays(-18), "BS. Lê Quốc Khánh", "Tim mạch", today.AddDays(24)),
                    new PatientVisitSummary(74, today.AddDays(-58), "BS. Lê Quốc Khánh", "Tim mạch", today.AddDays(-20)),
                    new PatientVisitSummary(52, today.AddDays(-132), "BS. Võ Hoàng Nam", "Mắt", null)
                ],
                CreatedAt = now.AddDays(-9),
                LastUpdatedAt = now.AddDays(-4),
                LastUpdatedBy = "Quản trị viên hệ thống"
            },
            new PatientRecord
            {
                PatientId = 10, FullName = "Lý Thanh Thảo", DateOfBirth = new DateOnly(2002, 7, 15),
                Gender = "Nữ", Phone = "0945667788", Address = "99 Pasteur, Quận 1, TP.HCM",
                TierId = 1, VisitCount = 0, InsuranceCardNumber = null,
                Allergies = [new PatientAllergyInput("Ibuprofen", "Đau dạ dày")],
                RecentVisits = [],
                CreatedAt = now.AddDays(-10),
                LastUpdatedAt = now.AddDays(-10),
                LastUpdatedBy = "Lễ tân Trần Thị Bình"
            }
        ];
    }

    private sealed class PatientRecord
    {
        public int PatientId { get; init; }
        public string FullName { get; set; } = string.Empty;
        public DateOnly DateOfBirth { get; set; }
        public string Gender { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public int TierId { get; set; }
        public int VisitCount { get; set; }
        public string? InsuranceCardNumber { get; set; }
        public int? InsuranceLevelId { get; set; }
        public DateOnly? InsuranceExpiryDate { get; set; }
        public List<PatientAllergyInput> Allergies { get; set; } = [];
        public List<PatientVisitSummary> RecentVisits { get; set; } = [];
        public bool IsDeleted { get; set; }
        public DateTime CreatedAt { get; init; }
        public DateTime LastUpdatedAt { get; set; }
        public string LastUpdatedBy { get; set; } = string.Empty;
    }
}
