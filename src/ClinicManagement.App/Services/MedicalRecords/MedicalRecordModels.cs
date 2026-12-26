using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.Services.MedicalRecords;

public static class ExaminationStates
{
    public const string Waiting = "Đã đến";
    public const string InProgress = "Đang khám";
    public const string Completed = "Đã khám";
    public const string Scheduled = "Đã đặt";
    public const string NoShow = "Vắng mặt";
    public const string Cancelled = "Đã hủy";
}

public sealed record DoctorQueueItem(
    int AppointmentId,
    string AppointmentCode,
    int? VisitId,
    int PatientId,
    string PatientCode,
    string PatientName,
    int PatientAge,
    string PatientGender,
    string PatientPhone,
    string PatientTierName,
    decimal PatientTierDiscountPercent,
    string? InsuranceBadge,
    bool IsReturningPatient,
    bool IsFollowUpAppointment,
    bool HasAllergies,
    string AllergySummary,
    int DoctorId,
    string DoctorName,
    string SpecialtyName,
    DateTime StartTime,
    DateTime EndTime,
    string Reason,
    string AppointmentStatus,
    string ExaminationState,
    bool HasSavedVisit);

public sealed record DoctorQueueSummary(
    DateOnly Date,
    int DoctorId,
    string DoctorName,
    string SpecialtyName,
    int TotalCount,
    int WaitingCount,
    int InProgressCount,
    int CompletedCount,
    int NoShowCount,
    IReadOnlyList<DoctorQueueItem> Items);

public sealed record VisitPrescriptionItem(
    string MedicineName,
    string Unit,
    int Quantity,
    string Dosage);

public sealed record VisitServiceItem(
    string ServiceName,
    int Quantity,
    decimal UnitPrice,
    int ServiceId = 0,
    string ServiceCode = "",
    bool IsInsuranceCovered = false);

/// <summary>Active catalog service that can be ordered during an examination (INV-10).</summary>
public sealed record OrderableServiceItem(
    int ServiceId,
    string ServiceCode,
    string Name,
    string Category,
    decimal Price,
    bool IsInsuranceCovered);

public sealed record VisitServiceInput(
    int ServiceId,
    int Quantity);

/// <summary>
/// Full clinical visit record visible ONLY to Doctor and Admin (ViewClinicalDetails, REC-01..REC-05, BR-13).
/// </summary>
public sealed record VisitRecordDetail(
    int VisitId,
    string VisitCode,
    int AppointmentId,
    int PatientId,
    string PatientCode,
    string PatientName,
    int DoctorId,
    int DoctorAccountId,
    string DoctorName,
    string SpecialtyName,
    DateTime VisitDateTime,
    string AppointmentReason,
    string Symptoms,
    string Diagnosis,
    string Note,
    DateOnly? FollowUpDate,
    DateTime CreatedAt,
    bool CanCurrentDoctorEdit,
    int? PrescriptionId,
    IReadOnlyList<VisitPrescriptionItem> PrescriptionItems,
    IReadOnlyList<VisitServiceItem> Services,
    int? InvoiceId,
    string? InvoiceStatus);

/// <summary>
/// Administrative-only visit summary safe for Receptionist (REC-06, BR-13).
/// </summary>
public sealed record VisitAdministrativeSummary(
    int VisitId,
    DateOnly VisitDate,
    string DoctorName,
    string SpecialtyName,
    DateOnly? FollowUpDate);

public sealed record ExaminationSessionDetail(
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    DateOnly PatientDateOfBirth,
    int PatientAge,
    string PatientGender,
    string PatientPhone,
    string PatientAddress,
    string PatientTierName,
    decimal PatientTierDiscountPercent,
    string? InsuranceCardNumber,
    decimal? InsuranceCoveragePercent,
    DateOnly? InsuranceExpiryDate,
    bool IsInsuranceValid,
    IReadOnlyList<PatientAllergyInput> Allergies,
    int DoctorId,
    int DoctorAccountId,
    string DoctorName,
    string SpecialtyName,
    DateTime AppointmentStartTime,
    DateTime AppointmentEndTime,
    string AppointmentReason,
    string AppointmentStatus,
    bool CanCurrentDoctorEdit,
    VisitRecordDetail? CurrentVisit,
    IReadOnlyList<VisitRecordDetail> PastVisits);

/// <param name="Services">Null keeps the saved service list unchanged; an empty list removes every ordered service.</param>
public sealed record SaveVisitRequest(
    int AppointmentId,
    int? VisitId,
    string Symptoms,
    string Diagnosis,
    string Note,
    DateOnly? FollowUpDate,
    bool CompleteExamination,
    IReadOnlyList<VisitServiceInput>? Services = null);

public sealed record SaveVisitResult(
    bool Succeeded,
    string Message,
    int? VisitId = null)
{
    public static SaveVisitResult Success(string message, int visitId) => new(true, message, visitId);
    public static SaveVisitResult Failure(string message) => new(false, message, null);
}

public sealed record FollowUpDuePatientItem(
    int VisitId,
    int PatientId,
    string PatientCode,
    string PatientName,
    string PatientPhone,
    DateOnly LastVisitDate,
    string DoctorName,
    string SpecialtyName,
    DateOnly FollowUpDate);
