namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// Fullstack medical record & clinical history service contract (REC-01..REC-07, APT-08, BR-03, BR-13).
/// </summary>
public interface IMedicalRecordService
{
    bool IsMockDataSource { get; }

    Task<DoctorQueueSummary> GetDoctorQueueAsync(
        DateOnly date,
        string? statusFilter = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default);

    Task<ExaminationSessionDetail?> GetExaminationSessionAsync(
        int appointmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns active catalog services a doctor can order during an examination (INV-10). Catalog data only, no patient data.
    /// </summary>
    Task<IReadOnlyList<OrderableServiceItem>> GetOrderableServicesAsync(
        CancellationToken cancellationToken = default);

    Task<SaveVisitResult> SaveVisitAsync(
        SaveVisitRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns full clinical visit history for Doctor and Admin ONLY (throws UnauthorizedAccessException for Receptionist — BR-13).
    /// </summary>
    Task<IReadOnlyList<VisitRecordDetail>> GetPatientClinicalHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns single clinical visit detail by VisitId for Doctor and Admin ONLY (BR-13).
    /// </summary>
    Task<VisitRecordDetail?> GetVisitDetailAsync(
        int visitId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns administrative-only visit summary for Receptionist, Doctor, and Admin (REC-06, BR-13).
    /// </summary>
    Task<IReadOnlyList<VisitAdministrativeSummary>> GetPatientAdministrativeHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns patients due for follow-up in the given date window (REC-07).
    /// </summary>
    Task<IReadOnlyList<FollowUpDuePatientItem>> GetFollowUpDuePatientsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default);
}
