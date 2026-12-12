using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.ViewModels.Patients;

public sealed class PatientVisitRowViewModel
{
    public PatientVisitRowViewModel(PatientVisitSummary summary, bool isLatest)
    {
        ArgumentNullException.ThrowIfNull(summary);
        VisitId = summary.VisitId;
        IsLatest = isLatest;
        VisitDateDisplay = summary.VisitDate.ToString("dd/MM/yyyy");
        DoctorName = summary.DoctorName;
        SpecialtyName = summary.SpecialtyName;

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (!summary.FollowUpDate.HasValue)
        {
            FollowUpDisplay = "—";
            IsFollowUpHighlighted = false;
        }
        else
        {
            var date = summary.FollowUpDate.Value;
            var delta = date.DayNumber - today.DayNumber;
            FollowUpDisplay = delta switch
            {
                0 => $"{date:dd/MM/yyyy} (Hôm nay)",
                > 0 and <= 7 => $"{date:dd/MM/yyyy} (Sau {delta} ngày)",
                < 0 and >= -7 => $"{date:dd/MM/yyyy} (Quá hạn {-delta} ngày)",
                _ => date.ToString("dd/MM/yyyy")
            };
            IsFollowUpHighlighted = isLatest && delta is >= -7 and <= 7;
        }
    }

    public int VisitId { get; }
    public bool IsLatest { get; }
    public string VisitDateDisplay { get; }
    public string DoctorName { get; }
    public string SpecialtyName { get; }
    public string FollowUpDisplay { get; }
    public bool IsFollowUpHighlighted { get; }
}
