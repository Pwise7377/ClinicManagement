using ClinicManagement.App.Services.Authentication;

namespace ClinicManagement.App.Services.Appointments;

public interface IAppointmentService
{
    bool IsMockDataSource { get; }
    Task<AppointmentLookups> GetLookupsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AppointmentListItem>> GetAppointmentsAsync(AppointmentQuery query, CancellationToken cancellationToken = default);
    Task<OperationResult> RescheduleAsync(RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);
    Task<OperationResult> CancelAsync(CancelAppointmentRequest request, CancellationToken cancellationToken = default);
    Task<OperationResult> UpdateStatusAsync(int appointmentId, string newStatus, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AppointmentPatientOption>> SearchPatientsAsync(string? keyword, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DoctorScheduleSlot>> GetDoctorScheduleSlotsAsync(int doctorId, DateOnly date, CancellationToken cancellationToken = default);
    Task<OperationResult> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);
}
