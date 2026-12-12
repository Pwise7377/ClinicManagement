namespace ClinicManagement.App.Services.Patients;

public sealed record InsuranceLookupResult(
    bool IsValid,
    bool IsExpired,
    string Message,
    string? NormalizedCardNumber,
    int? SuggestedLevelId,
    string? BenefitGroupLabel,
    DateOnly? ValidFrom,
    DateOnly? ExpiryDate,
    DateTime CheckedAt);

/// <summary>
/// External BHYT insurance card verification contract (PAT-09, NFR-11).
/// Project build uses MockInsuranceLookupService; production can swap in the BHXH portal client.
/// </summary>
public interface IInsuranceLookupService
{
    Task<InsuranceLookupResult> LookupAsync(string cardNumber, CancellationToken cancellationToken = default);
}
