using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.ViewModels.Patients;

public sealed class PatientRowViewModel
{
    public PatientRowViewModel(PatientListItem model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        var today = DateOnly.FromDateTime(DateTime.Today);
        IsInsuranceExpired = model.InsuranceCardNumber is not null &&
                             model.InsuranceExpiryDate.HasValue &&
                             model.InsuranceExpiryDate.Value < today;
    }

    public PatientListItem Model { get; }
    public int PatientId => Model.PatientId;
    public string PatientCode => Model.PatientCode;
    public string FullName => Model.FullName;
    public string DateOfBirthDisplay => Model.DateOfBirth.ToString("dd/MM/yyyy");
    public string Gender => Model.Gender;
    public string Phone => Model.Phone;
    public string Address => Model.Address;
    public string TierName => Model.TierName;
    public bool IsVipTier => Model.TierDiscountPercent > 0;
    public bool IsReturningPatient => Model.IsReturningPatient;
    public string PatientTypeDisplay => Model.IsReturningPatient ? "Bệnh nhân cũ" : "Bệnh nhân mới";
    public bool IsInsuranceExpired { get; }

    public string InsuranceSummary
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Model.InsuranceCardNumber))
            {
                return "Không có";
            }

            var coverage = Model.InsuranceCoveragePercent.HasValue
                ? $" ({Model.InsuranceCoveragePercent.Value:0.#}%)"
                : string.Empty;
            var expiryNote = IsInsuranceExpired ? " • Hết hạn" : string.Empty;
            return $"{Model.InsuranceCardNumber}{coverage}{expiryNote}";
        }
    }

    public string AllergyTooltip => Model.Allergies.Count == 0
        ? "Không ghi nhận dị ứng"
        : string.Join(", ", Model.Allergies.Select(a => string.IsNullOrWhiteSpace(a.Note)
            ? a.ActiveIngredient
            : $"{a.ActiveIngredient} ({a.Note})"));
}
