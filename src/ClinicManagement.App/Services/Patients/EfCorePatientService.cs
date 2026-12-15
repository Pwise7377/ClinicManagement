using System.Data;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using Microsoft.EntityFrameworkCore;


namespace ClinicManagement.App.Services.Patients;

public sealed class EfCorePatientService : IPatientService
{
    private const int FollowUpHorizonDays = 7;

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;

    public EfCorePatientService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);
        ArgumentNullException.ThrowIfNull(authorizationService);
        _dbContextFactory = dbContextFactory;
        _authorizationService = authorizationService;
    }

    public bool IsMockDataSource => false;

    public async Task<PatientLookups> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        await using var db = _dbContextFactory();

        var tiers = await db.PatientTiers.AsNoTracking()
            .OrderBy(t => t.TierId)
            .Select(t => new PatientTierOption(t.TierId, t.Name, t.DiscountPercent))
            .ToListAsync(cancellationToken);

        var insuranceLevels = await db.InsuranceLevels.AsNoTracking()
            .OrderBy(l => l.LevelId)
            .Select(l => new InsuranceLevelOption(l.LevelId, l.Name, l.CoveragePercent))
            .ToListAsync(cancellationToken);

        return new PatientLookups(tiers, insuranceLevels);
    }

    public async Task<PatientOverviewStats> GetOverviewStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        await using var db = _dbContextFactory();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var windowStart = today.AddDays(-FollowUpHorizonDays);
        var windowEnd = today.AddDays(FollowUpHorizonDays);

        var totalActive = await db.Patients.AsNoTracking()
            .CountAsync(p => !p.IsDeleted, cancellationToken);

        var followUpDue = await db.Visits.AsNoTracking()
            .Where(v => v.FollowUpDate != null
                && v.FollowUpDate >= windowStart
                && v.FollowUpDate <= windowEnd
                && !v.Appointment.Patient.IsDeleted)
            .Select(v => v.Appointment.PatientId)
            .Distinct()
            .CountAsync(cancellationToken);

        return new PatientOverviewStats(totalActive, followUpDue);
    }

    public async Task<PagedResult<PatientListItem>> SearchAsync(PatientQuery query, CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        ArgumentNullException.ThrowIfNull(query);

        var pageSize = Math.Clamp(query.PageSize, 1, 50);
        var requestedPage = Math.Max(1, query.PageNumber);

        await using var db = _dbContextFactory();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var baseQuery = ApplyFilters(db.Patients.AsNoTracking(), query, today);

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / pageSize);
        var safePage = Math.Min(requestedPage, totalPages);

        var ordered = baseQuery
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.PatientId)
            .Skip((safePage - 1) * pageSize)
            .Take(pageSize);

        var items = await ProjectAndMaterializeAsync(ordered, cancellationToken);

        return new PagedResult<PatientListItem>(items, totalCount, safePage, pageSize);
    }

    public async Task<IReadOnlyList<PatientListItem>> ExportAsync(PatientQuery query, CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);
        ArgumentNullException.ThrowIfNull(query);

        await using var db = _dbContextFactory();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var ordered = ApplyFilters(db.Patients.AsNoTracking(), query, today)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.PatientId);

        var items = await ProjectAndMaterializeAsync(ordered, cancellationToken);
        return items;
    }

    public async Task<PatientListItem?> GetByIdAsync(int patientId, CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewPatientSummary);

        await using var db = _dbContextFactory();

        var single = db.Patients.AsNoTracking()
            .Where(p => p.PatientId == patientId && !p.IsDeleted);

        var items = await ProjectAndMaterializeAsync(single, cancellationToken);
        var item = items.FirstOrDefault();
        if (item is null)
        {
            return null;
        }

        // BR-13: receptionists see admin-only visit summary (no diagnosis/symptoms/prescription).
        // PatientVisitSummary intentionally contains only VisitDate/DoctorName/SpecialtyName/FollowUpDate,
        // so RecentVisits is safe to expose to any user with ViewPatientSummary.
        var recent = await db.Visits.AsNoTracking()
            .Where(v => v.Appointment.PatientId == patientId)
            .OrderByDescending(v => v.Appointment.StartTime)
            .Take(5)
            .Select(v => new
            {
                v.VisitId,
                v.Appointment.StartTime,
                DoctorName = v.Appointment.Doctor.Account.FullName,
                SpecialtyName = v.Appointment.Doctor.Specialty.Name,
                v.FollowUpDate
            })
            .ToListAsync(cancellationToken);

        var recentVisits = recent
            .Select(r => new PatientVisitSummary(
                r.VisitId,
                DateOnly.FromDateTime(r.StartTime),
                r.DoctorName,
                r.SpecialtyName,
                r.FollowUpDate))
            .ToList();

        return item with { RecentVisits = recentVisits };
    }

    public async Task<OperationResult> SaveAsync(PatientSaveRequest request, CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManagePatients);
        ArgumentNullException.ThrowIfNull(request);

        // ---- Validate & normalize input (mirror InMemoryPatientService behaviour) ----
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var gender = request.Gender?.Trim() ?? string.Empty;
        var phone = (request.Phone ?? string.Empty).Trim().Replace(".", string.Empty).Replace(" ", string.Empty);
        var address = request.Address?.Trim() ?? string.Empty;
        var cardNumber = string.IsNullOrWhiteSpace(request.InsuranceCardNumber)
            ? null
            : request.InsuranceCardNumber.Trim().Replace(" ", string.Empty).ToUpperInvariant();

        if (fullName.Length == 0 || fullName.Length > 100)
        {
            return OperationResult.Failure("Họ và tên không được để trống và tối đa 100 ký tự.");
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (request.DateOfBirth > today || request.DateOfBirth.Year < 1900)
        {
            return OperationResult.Failure("Ngày sinh không hợp lệ (không được ở tương lai).");
        }

        if (gender is not ("Nam" or "Nữ" or "Khác"))
        {
            return OperationResult.Failure("Vui lòng chọn giới tính hợp lệ.");
        }

        if (phone.Length < 9 || phone.Length > 15 || !phone.All(char.IsAsciiDigit))
        {
            return OperationResult.Failure("Số điện thoại phải gồm 9 đến 15 chữ số.");
        }

        if (address.Length == 0 || address.Length > 200)
        {
            return OperationResult.Failure("Địa chỉ không được để trống và tối đa 200 ký tự.");
        }

        if (cardNumber is not null)
        {
            if (cardNumber.Length < 10 || cardNumber.Length > 15 || !cardNumber.All(char.IsAsciiLetterOrDigit))
            {
                return OperationResult.Failure("Mã thẻ BHYT phải gồm 10 đến 15 ký tự chữ hoặc số.");
            }

            if (!request.InsuranceLevelId.HasValue)
            {
                return OperationResult.Failure("Vui lòng chọn mức hưởng BHYT hợp lệ.");
            }

            if (!request.InsuranceExpiryDate.HasValue)
            {
                return OperationResult.Failure("Vui lòng nhập hạn sử dụng thẻ BHYT.");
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
            : request.UpdatedBy!.Trim();

        var canEditTier = _authorizationService.HasPermission(ClinicPermission.ManagePatientTiers);

        await using var db = _dbContextFactory();

        // Lookup validation against DB (tier + insurance level must exist)
        var tierExists = await db.PatientTiers.AsNoTracking()
            .AnyAsync(t => t.TierId == request.TierId, cancellationToken);
        if (!tierExists)
        {
            return OperationResult.Failure("Hạng khách hàng không hợp lệ.");
        }

        if (cardNumber is not null)
        {
            var levelExists = await db.InsuranceLevels.AsNoTracking()
                .AnyAsync(l => l.LevelId == request.InsuranceLevelId!.Value, cancellationToken);
            if (!levelExists)
            {
                return OperationResult.Failure("Vui lòng chọn mức hưởng BHYT hợp lệ.");
            }
        }

        // Serializable transaction guards:
        //  - BR-01 uniqueness of InsuranceCard.CardNumber across active patients
        //  - race between Save and SoftDelete on the same patient
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            if (cardNumber is not null)
            {
                var ownedByOther = await db.InsuranceCards
                    .AnyAsync(c => c.CardNumber == cardNumber
                        && !c.Patient.IsDeleted
                        && (request.PatientId == null || c.PatientId != request.PatientId.Value),
                        cancellationToken);
                if (ownedByOther)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return OperationResult.Failure("Mã thẻ BHYT đã thuộc về một bệnh nhân khác.");
                }
            }

            Patient patient;
            string successMessage;

            if (request.PatientId is null)
            {
                var effectiveTierId = canEditTier ? request.TierId : 1;
                var now = DateTime.Now;

                patient = new Patient
                {
                    FullName = fullName,
                    DateOfBirth = request.DateOfBirth,
                    Gender = gender,
                    Phone = phone,
                    Address = address,
                    TierId = effectiveTierId,
                    IsDeleted = false,
                    CreatedAt = now,
                    LastUpdatedAt = now,
                    LastUpdatedBy = updatedBy
                };

                db.Patients.Add(patient);
                await db.SaveChangesAsync(cancellationToken);

                successMessage = $"Đã thêm bệnh nhân \"{patient.FullName}\" ({FormatCode(patient.PatientId)}).";
            }
            else
            {
                patient = await db.Patients
                    .Include(p => p.PatientAllergies)
                    .Include(p => p.InsuranceCards)
                    .FirstOrDefaultAsync(p => p.PatientId == request.PatientId.Value && !p.IsDeleted, cancellationToken)
                    ?? throw new PatientNotFoundException();

                patient.FullName = fullName;
                patient.DateOfBirth = request.DateOfBirth;
                patient.Gender = gender;
                patient.Phone = phone;
                patient.Address = address;
                if (canEditTier)
                {
                    patient.TierId = request.TierId;
                }
                patient.LastUpdatedAt = DateTime.Now;
                patient.LastUpdatedBy = updatedBy;

                successMessage = $"Đã lưu thay đổi hồ sơ bệnh nhân \"{patient.FullName}\" ({FormatCode(patient.PatientId)}).";
            }

            // ---- Sync allergies (simple strategy: replace all) ----
            // PatientAllergy has no external FK, safe to delete + re-add.
            if (request.PatientId is not null)
            {
                var existingAllergies = patient.PatientAllergies.ToList();
                if (existingAllergies.Count > 0)
                {
                    db.PatientAllergies.RemoveRange(existingAllergies);
                }
            }
            foreach (var allergy in cleanedAllergies)
            {
                db.PatientAllergies.Add(new PatientAllergy
                {
                    PatientId = patient.PatientId,
                    ActiveIngredient = allergy.ActiveIngredient,
                    Note = allergy.Note
                });
            }

            // ---- Sync insurance card (keep history for Invoice FK integrity) ----
            // - If a card number is supplied: upsert the row that matches that number for this patient.
            //   Previous cards with a different number are kept (Invoices may still reference them).
            // - If card number is null: leave existing cards untouched.
            if (cardNumber is not null)
            {
                var existingCard = patient.InsuranceCards
                    .FirstOrDefault(c => string.Equals(c.CardNumber, cardNumber, StringComparison.OrdinalIgnoreCase));

                if (existingCard is null)
                {
                    db.InsuranceCards.Add(new InsuranceCard
                    {
                        PatientId = patient.PatientId,
                        CardNumber = cardNumber,
                        LevelId = request.InsuranceLevelId!.Value,
                        ExpiryDate = request.InsuranceExpiryDate!.Value
                    });
                }
                else
                {
                    existingCard.LevelId = request.InsuranceLevelId!.Value;
                    existingCard.ExpiryDate = request.InsuranceExpiryDate!.Value;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return OperationResult.Success(successMessage);
        }
        catch (PatientNotFoundException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return OperationResult.Failure("Không tìm thấy hồ sơ bệnh nhân cần cập nhật.");
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return OperationResult.Failure($"Không thể lưu hồ sơ bệnh nhân: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    public async Task<OperationResult> SoftDeleteAsync(int patientId, CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManagePatients);

        await using var db = _dbContextFactory();

        var patient = await db.Patients
            .FirstOrDefaultAsync(p => p.PatientId == patientId && !p.IsDeleted, cancellationToken);
        if (patient is null)
        {
            return OperationResult.Failure("Không tìm thấy bệnh nhân.");
        }

        patient.IsDeleted = true;
        patient.LastUpdatedAt = DateTime.Now;
        patient.LastUpdatedBy = "Nhân viên tiếp đón";

        await db.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(
            $"Đã ẩn hồ sơ bệnh nhân \"{patient.FullName}\" ({FormatCode(patient.PatientId)}).");
    }


    // ----------------------------- Helpers -----------------------------

    private static IQueryable<Patient> ApplyFilters(IQueryable<Patient> source, PatientQuery query, DateOnly today)
    {
        source = source.Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var keyword = query.SearchTerm.Trim();
            var digits = new string(keyword.Where(char.IsDigit).ToArray());

            int? parseId = null;
            if (keyword.StartsWith("BN", StringComparison.OrdinalIgnoreCase) && int.TryParse(keyword[2..], out var id))
            {
                parseId = id;
            }

            source = source.Where(p =>
                p.FullName.Contains(keyword)
                || (digits.Length > 0 && p.Phone.Contains(digits))
                || p.InsuranceCards.Any(c => c.CardNumber.Contains(keyword))
                || (parseId != null && p.PatientId == parseId.Value));
        }

        if (query.TierId.HasValue)
            source = source.Where(p => p.TierId == query.TierId.Value);

        if (query.IsReturning.HasValue)
        {
            source = query.IsReturning.Value
                ? source.Where(p => p.Appointments.Any(a => a.Visit != null))
                : source.Where(p => !p.Appointments.Any(a => a.Visit != null));
        }

        if (!string.IsNullOrWhiteSpace(query.Gender))
            source = source.Where(p => p.Gender == query.Gender);

        if (query.BirthYearFrom.HasValue)
            source = source.Where(p => p.DateOfBirth.Year >= query.BirthYearFrom.Value);

        if (query.BirthYearTo.HasValue)
            source = source.Where(p => p.DateOfBirth.Year <= query.BirthYearTo.Value);

        if (query.OnlyFollowUpDue)
        {
            var start = today.AddDays(-FollowUpHorizonDays);
            var end = today.AddDays(FollowUpHorizonDays);
            source = source.Where(p => p.Appointments.Any(a => a.Visit != null
                && a.Visit.FollowUpDate >= start
                && a.Visit.FollowUpDate <= end));
        }

        return source;
    }

    private static async Task<List<PatientListItem>> ProjectAndMaterializeAsync(
        IQueryable<Patient> source,
        CancellationToken cancellationToken)
    {
        var rows = await source.Select(p => new
        {
            p.PatientId,
            p.FullName,
            p.DateOfBirth,
            p.Gender,
            p.Phone,
            p.Address,
            p.TierId,
            TierName = p.PatientTier.Name,
            TierDiscountPercent = p.PatientTier.DiscountPercent,
            p.CreatedAt,
            p.LastUpdatedAt,
            p.LastUpdatedBy,

            VisitCount = p.Appointments.Count(a => a.Visit != null),

            LatestCard = p.InsuranceCards
                .OrderByDescending(c => c.ExpiryDate)
                .Select(c => new
                {
                    c.CardNumber,
                    c.LevelId,
                    LevelName = c.InsuranceLevel.Name,
                    c.InsuranceLevel.CoveragePercent,
                    c.ExpiryDate
                })
                .FirstOrDefault(),

            LatestVisitAppointment = p.Appointments
                .Where(a => a.Visit != null)
                .OrderByDescending(a => a.StartTime)
                .Select(a => new
                {
                    a.StartTime,
                    FollowUpDate = a.Visit!.FollowUpDate
                })
                .FirstOrDefault(),

            Allergies = p.PatientAllergies
                .Select(a => new PatientAllergyInput(a.ActiveIngredient, a.Note))
                .ToList()
        }).ToListAsync(cancellationToken);

        return rows.Select(r => new PatientListItem(
            r.PatientId,
            FormatCode(r.PatientId),
            r.FullName,
            r.DateOfBirth,
            r.Gender,
            r.Phone,
            r.Address,
            r.TierId,
            r.TierName,
            r.TierDiscountPercent,
            r.VisitCount > 0,
            r.VisitCount,
            r.LatestCard?.CardNumber,
            r.LatestCard?.LevelId,
            r.LatestCard?.LevelName,
            r.LatestCard?.CoveragePercent,
            r.LatestCard?.ExpiryDate,
            r.Allergies,
            r.CreatedAt,
            r.LatestVisitAppointment != null ? DateOnly.FromDateTime(r.LatestVisitAppointment.StartTime) : null,
            r.LatestVisitAppointment?.FollowUpDate,
            RecentVisits: null,
            LastUpdatedAt: r.LastUpdatedAt,
            LastUpdatedBy: r.LastUpdatedBy)).ToList();
    }

    private static string FormatCode(int patientId) => $"BN{patientId:D4}";

    private sealed class PatientNotFoundException : Exception;
}
