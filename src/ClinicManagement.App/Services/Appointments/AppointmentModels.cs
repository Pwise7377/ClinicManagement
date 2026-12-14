namespace ClinicManagement.App.Services.Appointments;

public static class AppointmentStatuses
{
    public const string Scheduled = "Đã đặt";
    public const string CheckedIn = "Đã đến";
    public const string Examined = "Đã khám";
    public const string Cancelled = "Đã hủy";
    public const string NoShow = "Vắng mặt";

    public static IReadOnlyList<string> All { get; } =
    [
        Scheduled,
        CheckedIn,
        Examined,
        Cancelled,
        NoShow
    ];
}

public sealed record SpecialtyOption(int SpecialtyId, string Name);

public sealed record DoctorOption(int DoctorId, string FullName, int SpecialtyId, string SpecialtyName)
{
    public string DisplayName => $"{FullName} ({SpecialtyName})";
}

public sealed record AppointmentLookups(
    IReadOnlyList<SpecialtyOption> Specialties,
    IReadOnlyList<DoctorOption> Doctors);

public sealed record AppointmentListItem(
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    int PatientAge,
    string PatientGender,
    string PatientPhone,
    string PatientAddress,
    string PatientTierName,
    decimal PatientTierDiscountPercent,
    bool IsReturningPatient,
    string? InsuranceSummary,
    int DoctorId,
    string DoctorName,
    int SpecialtyId,
    string SpecialtyName,
    DateTime StartTime,
    DateTime EndTime,
    string Reason,
    string Status,
    string? CancelReason,
    bool IsFollowUp,
    DateOnly? FollowUpDate,
    DateTime CreatedAt);

public sealed record AppointmentQuery(
    DateOnly StartDate,
    DateOnly EndDate,
    int? SpecialtyId = null,
    int? DoctorId = null,
    string? Status = null,
    string? SearchTerm = null);

public sealed record RescheduleAppointmentRequest(
    int AppointmentId,
    int DoctorId,
    DateTime NewStartTime,
    DateTime NewEndTime,
    string Reason);

public sealed record CancelAppointmentRequest(
    int AppointmentId,
    string CancelReason);

public sealed record AppointmentPatientOption(
    int PatientId,
    string PatientCode,
    string FullName,
    int Age,
    string Gender,
    string Phone,
    string Address,
    string TierName,
    decimal TierDiscountPercent,
    bool IsReturningPatient,
    string? InsuranceSummary)
{
    public string DisplaySummary => $"{PatientCode} — {FullName} ({Phone})";
    public string AgeGenderDisplay => $"{Age} tuổi • {Gender}";
    public bool IsVip => TierDiscountPercent > 0m;
}

public sealed record DoctorScheduleSlot(
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsWithinApprovedShift,
    bool IsBooked,
    string? ConflictSummary)
{
    public bool IsAvailable => IsWithinApprovedShift && !IsBooked;
    public string StartLabel => $"{StartTime:HH:mm}";
    public string TimeRangeLabel => $"{StartTime:HH:mm} – {EndTime:HH:mm}";
}

public sealed record CreateAppointmentRequest(
    int PatientId,
    int DoctorId,
    DateTime StartTime,
    DateTime EndTime,
    string Reason);
