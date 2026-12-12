using ClinicManagement.App.Services.MedicalRecords;

namespace ClinicManagement.App.ViewModels.MedicalRecords;

public sealed class DoctorQueueRowViewModel
{
    public DoctorQueueRowViewModel(DoctorQueueItem model, int rowIndex)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        RowIndex = rowIndex;
    }

    public DoctorQueueItem Model { get; }
    public int RowIndex { get; }
    public int AppointmentId => Model.AppointmentId;
    public string AppointmentCode => Model.AppointmentCode;
    public string TimeDisplay => Model.StartTime.ToString("HH:mm");
    public string PatientCode => Model.PatientCode;
    public string PatientName => Model.PatientName;
    public string AgeGenderDisplay => $"{Model.PatientAge} tuổi / {Model.PatientGender}";
    public string Phone => Model.PatientPhone;
    public string Reason => Model.Reason;
    public string TierName => Model.PatientTierName;
    public bool IsVip => Model.PatientTierDiscountPercent > 0m && Model.PatientTierDiscountPercent < 10m;
    public bool IsVvip => Model.PatientTierDiscountPercent >= 10m;
    public bool HasInsurance => !string.IsNullOrWhiteSpace(Model.InsuranceBadge);
    public string InsuranceBadge => Model.InsuranceBadge ?? string.Empty;
    public bool IsFollowUpAppointment => Model.IsFollowUpAppointment;
    public bool HasAllergies => Model.HasAllergies;
    public string AllergyTooltip => Model.HasAllergies ? $"Dị ứng: {Model.AllergySummary}" : string.Empty;
    public string ExaminationState => Model.ExaminationState;

    public bool IsInProgress => Model.ExaminationState == ExaminationStates.InProgress;
    public bool IsWaiting => Model.ExaminationState == ExaminationStates.Waiting;
    public bool IsCompleted => Model.ExaminationState == ExaminationStates.Completed;
    public bool IsNoShow => Model.ExaminationState == ExaminationStates.NoShow;
    public bool CanOpen => !IsNoShow;

    public string ActionButtonLabel => Model.ExaminationState switch
    {
        ExaminationStates.InProgress => "Tiếp tục khám",
        ExaminationStates.Waiting or ExaminationStates.Scheduled => "Bắt đầu khám",
        ExaminationStates.Completed => "Xem lại hồ sơ",
        _ => "Không khả dụng"
    };
}

public sealed class ClinicalHistoryCardViewModel
{
    public ClinicalHistoryCardViewModel(VisitRecordDetail model, bool isLatest)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        IsLatest = isLatest;
        RelativeTimeLabel = BuildRelativeLabel(DateOnly.FromDateTime(model.VisitDateTime), isLatest);
    }

    public VisitRecordDetail Model { get; }
    public bool IsLatest { get; }
    public int VisitId => Model.VisitId;
    public string VisitCode => Model.VisitCode;
    public string VisitDateDisplay => Model.VisitDateTime.ToString("dd/MM/yyyy");
    public string VisitDateTimeDisplay => Model.VisitDateTime.ToString("dd/MM/yyyy HH:mm");
    public string RelativeTimeLabel { get; }
    public string DoctorName => Model.DoctorName;
    public string SpecialtyName => Model.SpecialtyName;
    public string DoctorAndSpecialty => $"{Model.DoctorName} ({Model.SpecialtyName})";
    public string AppointmentReason => string.IsNullOrWhiteSpace(Model.AppointmentReason) ? "—" : Model.AppointmentReason;
    public string Symptoms => string.IsNullOrWhiteSpace(Model.Symptoms) ? "—" : Model.Symptoms;
    public string Diagnosis => string.IsNullOrWhiteSpace(Model.Diagnosis) ? "Chưa ghi chẩn đoán" : Model.Diagnosis;
    public string Note => string.IsNullOrWhiteSpace(Model.Note) ? "Không có lời dặn bổ sung." : Model.Note;
    public bool CanCurrentDoctorEdit => Model.CanCurrentDoctorEdit;
    public bool HasFollowUp => Model.FollowUpDate.HasValue;
    public string FollowUpDisplay => Model.FollowUpDate.HasValue ? Model.FollowUpDate.Value.ToString("dd/MM/yyyy") : "Không hẹn tái khám";

    public bool HasPrescription => Model.PrescriptionItems.Count > 0;
    public string PrescriptionSummary => Model.PrescriptionItems.Count == 0
        ? "Chưa kê đơn thuốc"
        : string.Join(", ", Model.PrescriptionItems.Select(i => $"{i.MedicineName} ({i.Quantity} {i.Unit})"));

    public bool HasServices => Model.Services.Count > 0;
    public string ServicesSummary => Model.Services.Count == 0
        ? "Không có dịch vụ cận lâm sàng"
        : string.Join(", ", Model.Services.Select(s => $"{s.ServiceName} (x{s.Quantity})"));

    public string InvoiceSummary => Model.InvoiceId.HasValue
        ? $"HĐ #{Model.InvoiceId.Value} — {(string.Equals(Model.InvoiceStatus, "Paid", StringComparison.OrdinalIgnoreCase) ? "Đã thanh toán" : "Chưa thanh toán")}"
        : "Chưa lập hóa đơn";

    private static string BuildRelativeLabel(DateOnly visitDate, bool isLatest)
    {
        if (isLatest)
        {
            return "Gần nhất";
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var days = today.DayNumber - visitDate.DayNumber;
        if (days <= 0) return "Hôm nay";
        if (days < 30) return $"{days} ngày trước";
        var months = days / 30;
        if (months < 12) return $"{months} tháng trước";
        return $"Năm {visitDate.Year}";
    }
}
