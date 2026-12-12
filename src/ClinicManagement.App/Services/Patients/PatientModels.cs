namespace ClinicManagement.App.Services.Patients;

public sealed record PatientTierOption(int TierId, string Name, decimal DiscountPercent)
{
    public string DisplayName => DiscountPercent > 0
        ? $"{Name} (-{DiscountPercent:0.#}%)"
        : Name;
}

public sealed record InsuranceLevelOption(int LevelId, string Name, decimal CoveragePercent)
{
    public string DisplayName => $"{Name} ({CoveragePercent:0.#}%)";
}

public sealed record PatientAllergyInput(string ActiveIngredient, string Note);

/// <summary>
/// Administrative visit summary for receptionists & admins (REC-06, BR-13: strictly excludes diagnosis, symptoms, and prescription details).
/// </summary>
public sealed record PatientVisitSummary(
    int VisitId,
    DateOnly VisitDate,
    string DoctorName,
    string SpecialtyName,
    DateOnly? FollowUpDate);

public sealed record PatientLookups(
    IReadOnlyList<PatientTierOption> Tiers,
    IReadOnlyList<InsuranceLevelOption> InsuranceLevels);

public sealed record PatientOverviewStats(
    int TotalActivePatients,
    int FollowUpDueCount);

public sealed record PatientListItem(
    int PatientId,
    string PatientCode,
    string FullName,
    DateOnly DateOfBirth,
    string Gender,
    string Phone,
    string Address,
    int TierId,
    string TierName,
    decimal TierDiscountPercent,
    bool IsReturningPatient,
    int VisitCount,
    string? InsuranceCardNumber,
    int? InsuranceLevelId,
    string? InsuranceLevelName,
    decimal? InsuranceCoveragePercent,
    DateOnly? InsuranceExpiryDate,
    IReadOnlyList<PatientAllergyInput> Allergies,
    DateTime CreatedAt,
    DateOnly? LastVisitDate = null,
    DateOnly? NextFollowUpDate = null,
    IReadOnlyList<PatientVisitSummary>? RecentVisits = null,
    DateTime? LastUpdatedAt = null,
    string? LastUpdatedBy = null)
{
    public IReadOnlyList<PatientVisitSummary> Visits => RecentVisits ?? [];
    public DateTime EffectiveLastUpdatedAt => LastUpdatedAt ?? CreatedAt;
    public string EffectiveLastUpdatedBy => string.IsNullOrWhiteSpace(LastUpdatedBy)
        ? "Hệ thống tiếp đón"
        : LastUpdatedBy;
}

public sealed record PatientQuery(
    string? SearchTerm = null,
    int? TierId = null,
    bool? IsReturning = null,
    int PageNumber = 1,
    int PageSize = 10,
    string? Gender = null,
    int? BirthYearFrom = null,
    int? BirthYearTo = null,
    bool OnlyFollowUpDue = false);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling((double)TotalCount / PageSize);
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;
}

public sealed record PatientSaveRequest(
    int? PatientId,
    string FullName,
    DateOnly DateOfBirth,
    string Gender,
    string Phone,
    string Address,
    int TierId,
    string? InsuranceCardNumber,
    int? InsuranceLevelId,
    DateOnly? InsuranceExpiryDate,
    IReadOnlyList<PatientAllergyInput> Allergies,
    string? UpdatedBy = null);
