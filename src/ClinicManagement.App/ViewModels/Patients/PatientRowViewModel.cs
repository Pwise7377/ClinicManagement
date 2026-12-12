using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.ViewModels.Patients;

public sealed class PatientRowViewModel
{
    public PatientRowViewModel(PatientListItem model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        var today = DateOnly.FromDateTime(DateTime.Today);

        Age = CalculateAge(model.DateOfBirth, today);
        IsInsuranceExpired = model.InsuranceCardNumber is not null &&
                             model.InsuranceExpiryDate.HasValue &&
                             model.InsuranceExpiryDate.Value < today;

        IsLastVisitToday = model.LastVisitDate.HasValue && model.LastVisitDate.Value == today;
        IsFollowUpDue = model.NextFollowUpDate.HasValue &&
                        model.NextFollowUpDate.Value <= today.AddDays(7) &&
                        model.NextFollowUpDate.Value >= today.AddDays(-7);

        FollowUpShortLabel = BuildFollowUpShortLabel(model.NextFollowUpDate, today, model.VisitCount);
    }

    public PatientListItem Model { get; }
    public int PatientId => Model.PatientId;
    public string PatientCode => Model.PatientCode;
    public string FullName => Model.FullName;
    public int BirthYear => Model.DateOfBirth.Year;
    public int Age { get; }
    public string DateOfBirthDisplay => Model.DateOfBirth.ToString("dd/MM/yyyy");
    public string DemographicsDisplay => $"{BirthYear} ({Age}t) • {Gender}";
    public string Gender => Model.Gender;
    public string Phone => Model.Phone;
    public string FormattedPhone => FormatPhone(Model.Phone);
    public string Address => Model.Address;
    public string TierName => Model.TierName;
    public bool IsVipTier => Model.TierDiscountPercent > 0 && Model.TierDiscountPercent < 10m;
    public bool IsVvipTier => Model.TierDiscountPercent >= 10m;
    public bool IsReturningPatient => Model.IsReturningPatient;
    public string PatientTypeDisplay => Model.IsReturningPatient ? "Bệnh nhân cũ" : "Bệnh nhân mới";
    public int VisitCount => Model.VisitCount;
    public bool IsInsuranceExpired { get; }
    public bool IsLastVisitToday { get; }
    public bool IsFollowUpDue { get; }
    public bool HasAllergies => Model.Allergies.Count > 0;
    public int AllergyCount => Model.Allergies.Count;

    public string LastVisitDisplay => Model.LastVisitDate.HasValue
        ? Model.LastVisitDate.Value.ToString("dd/MM/yyyy")
        : "Chưa khám";

    public string FollowUpShortLabel { get; }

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

    private static int CalculateAge(DateOnly dob, DateOnly today)
    {
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }

    private static string FormatPhone(string raw)
    {
        if (raw.Length == 10 && raw.All(char.IsAsciiDigit))
        {
            return $"{raw[..4]}.{raw[4..7]}.{raw[7..]}";
        }

        return raw;
    }

    private static string BuildFollowUpShortLabel(DateOnly? nextFollowUp, DateOnly today, int visitCount)
    {
        if (nextFollowUp.HasValue)
        {
            var delta = nextFollowUp.Value.DayNumber - today.DayNumber;
            if (delta < 0 && delta >= -7)
            {
                return "Quá hạn TK";
            }

            if (delta == 0)
            {
                return "TK hôm nay";
            }

            if (delta is > 0 and <= 7)
            {
                return $"Tái khám (+{delta}ng)";
            }
        }

        return visitCount == 0 ? "BN mới" : $"{visitCount} lượt khám";
    }
}
