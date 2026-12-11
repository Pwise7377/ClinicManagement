using ClinicManagement.App.Services.Appointments;

namespace ClinicManagement.App.ViewModels.Appointments;

public sealed class AppointmentItemViewModel
{
    public AppointmentItemViewModel(AppointmentListItem model, bool canManage)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        var isMutable = canManage &&
                        model.Status is AppointmentStatuses.Scheduled or AppointmentStatuses.CheckedIn;
        CanCheckIn = canManage && model.Status == AppointmentStatuses.Scheduled;
        CanMarkNoShow = canManage && model.Status == AppointmentStatuses.Scheduled;
        CanReschedule = isMutable;
        CanCancel = isMutable;
    }

    public AppointmentListItem Model { get; }
    public int AppointmentId => Model.AppointmentId;
    public string AppointmentCode => Model.AppointmentCode;
    public string PatientCode => Model.PatientCode;
    public string PatientName => Model.PatientName;
    public int PatientAge => Model.PatientAge;
    public string PatientGender => Model.PatientGender;
    public string PatientAgeGenderDisplay => $"({Model.PatientAge} tuổi - {Model.PatientGender})";
    public string PatientPhone => Model.PatientPhone;
    public string PatientAddress => Model.PatientAddress;
    public string PatientTierName => Model.PatientTierName;
    public bool IsVipPatient => Model.PatientTierDiscountPercent > 0;
    public string PatientTierBadge => Model.PatientTierDiscountPercent > 0
        ? $"{Model.PatientTierName} (-{Model.PatientTierDiscountPercent:0.#}%)"
        : Model.PatientTierName;
    public bool IsReturningPatient => Model.IsReturningPatient;
    public string PatientTypeBadge => Model.IsReturningPatient ? "Bệnh nhân cũ" : "Bệnh nhân mới";
    public string InsuranceDisplay => string.IsNullOrWhiteSpace(Model.InsuranceSummary)
        ? "Chưa có thẻ BHYT"
        : Model.InsuranceSummary;
    public bool HasInsurance => !string.IsNullOrWhiteSpace(Model.InsuranceSummary);

    public string DoctorName => Model.DoctorName;
    public string SpecialtyName => Model.SpecialtyName;
    public string StartTimeShort => Model.StartTime.ToString("HH:mm");
    public string TimeRange => $"{Model.StartTime:HH:mm} – {Model.EndTime:HH:mm}";
    public string DateDisplay => Model.StartTime.ToString("dd/MM/yyyy");
    public int DurationMinutes => (int)Math.Round((Model.EndTime - Model.StartTime).TotalMinutes);
    public string DurationDisplay => $"{DurationMinutes} phút";
    public string Reason => Model.Reason;
    public string Status => Model.Status;
    public string? CancelReason => Model.CancelReason;
    public bool IsFollowUp => Model.IsFollowUp;
    public string FollowUpBadge => Model.FollowUpDate.HasValue
        ? $"Tái khám {Model.FollowUpDate.Value:dd/MM/yyyy}"
        : "Tái khám";

    public bool CanCheckIn { get; }
    public bool CanMarkNoShow { get; }
    public bool CanReschedule { get; }
    public bool CanCancel { get; }
    public bool HasCancelReason => !string.IsNullOrWhiteSpace(Model.CancelReason);

    public string StatusTooltip => HasCancelReason
        ? $"Lý do hủy: {Model.CancelReason}"
        : $"{StartTimeShort} • {PatientName} • {DoctorName} ({Status})";

    public string SelectedFooterSummary =>
        $"{PatientCode} - {PatientName} (Giờ hẹn: {StartTimeShort} | {DoctorName})";

    public bool IsScheduled => Status == AppointmentStatuses.Scheduled;
    public bool IsCheckedIn => Status == AppointmentStatuses.CheckedIn;
    public bool IsExamined => Status == AppointmentStatuses.Examined;
    public bool IsCancelled => Status == AppointmentStatuses.Cancelled;
    public bool IsNoShow => Status == AppointmentStatuses.NoShow;
}
