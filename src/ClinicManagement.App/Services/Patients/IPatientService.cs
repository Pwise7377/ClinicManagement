using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.Services.Patients;

public interface IPatientService
{
    bool IsMockDataSource { get; }
    Task<PatientLookups> GetLookupsAsync(CancellationToken cancellationToken = default);
    Task<PatientOverviewStats> GetOverviewStatsAsync(CancellationToken cancellationToken = default);
    Task<PagedResult<PatientListItem>> SearchAsync(PatientQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PatientListItem>> ExportAsync(PatientQuery query, CancellationToken cancellationToken = default);
    Task<PatientListItem?> GetByIdAsync(int patientId, CancellationToken cancellationToken = default);
    Task<OperationResult> SaveAsync(PatientSaveRequest request, CancellationToken cancellationToken = default);
    Task<OperationResult> SoftDeleteAsync(int patientId, CancellationToken cancellationToken = default);
}
