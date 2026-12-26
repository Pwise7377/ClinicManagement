namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// Routes medical record operations to EfCoreMedicalRecordService when SQL Server contains Appointment/Visit data,
/// and seamlessly falls back to InMemoryMedicalRecordService (with identical RBAC enforcement) while SQL Server
/// has not yet been seeded with Patients/Appointments.
/// </summary>
public sealed class SmartMedicalRecordService : IMedicalRecordService
{
    private readonly EfCoreMedicalRecordService _efCoreService;
    private readonly InMemoryMedicalRecordService _fallbackService;
    private volatile bool _useDatabase;
    private volatile bool _checkedOnce;

    public SmartMedicalRecordService(
        EfCoreMedicalRecordService efCoreService,
        InMemoryMedicalRecordService fallbackService)
    {
        _efCoreService = efCoreService ?? throw new ArgumentNullException(nameof(efCoreService));
        _fallbackService = fallbackService ?? throw new ArgumentNullException(nameof(fallbackService));
    }

    public bool IsMockDataSource => !_useDatabase;

    private async Task<IMedicalRecordService> ResolveAsync(CancellationToken cancellationToken)
    {
        if (!_checkedOnce || !_useDatabase)
        {
            _useDatabase = await _efCoreService.HasClinicalDatabaseDataAsync(cancellationToken);
            _checkedOnce = true;
        }

        return _useDatabase ? _efCoreService : _fallbackService;
    }

    public async Task<DoctorQueueSummary> GetDoctorQueueAsync(
        DateOnly date,
        string? statusFilter = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetDoctorQueueAsync(date, statusFilter, searchTerm, cancellationToken);
    }

    public async Task<ExaminationSessionDetail?> GetExaminationSessionAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetExaminationSessionAsync(appointmentId, cancellationToken);
    }

    public async Task<IReadOnlyList<OrderableServiceItem>> GetOrderableServicesAsync(
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetOrderableServicesAsync(cancellationToken);
    }

    public async Task<SaveVisitResult> SaveVisitAsync(
        SaveVisitRequest request,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.SaveVisitAsync(request, cancellationToken);
    }

    public async Task<IReadOnlyList<VisitRecordDetail>> GetPatientClinicalHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetPatientClinicalHistoryAsync(patientId, cancellationToken);
    }

    public async Task<VisitRecordDetail?> GetVisitDetailAsync(
        int visitId,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetVisitDetailAsync(visitId, cancellationToken);
    }

    public async Task<IReadOnlyList<VisitAdministrativeSummary>> GetPatientAdministrativeHistoryAsync(
        int patientId,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetPatientAdministrativeHistoryAsync(patientId, cancellationToken);
    }

    public async Task<IReadOnlyList<FollowUpDuePatientItem>> GetFollowUpDuePatientsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetFollowUpDuePatientsAsync(fromDate, toDate, cancellationToken);
    }
}
