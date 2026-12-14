namespace ClinicManagement.App.Services.Schedules;

public interface IWorkScheduleService
{
    bool IsMockDataSource { get; }

    Task<IReadOnlyList<ScheduleSpecialtyOption>> GetSpecialtyOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScheduleDoctorOption>> GetDoctorOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<WeeklyScheduleMatrix> GetWeeklyMatrixAsync(
        DateOnly weekStart,
        int? specialtyId = null,
        string? searchTerm = null,
        bool approvedOnly = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DoctorAvailabilityItem>> GetAvailabilitiesAsync(
        int? doctorId = null,
        int? specialtyId = null,
        string? statusFilter = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorkShiftItem>> GetChangeRequestedShiftsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorkShiftItem>> GetDoctorMonthShiftsAsync(
        int? doctorId,
        int year,
        int month,
        CancellationToken cancellationToken = default);

    // Admin actions (SCH-02, SCH-03, SCH-04, SCH-07)
    Task<ScheduleOperationResult<WorkShiftItem>> CreateShiftAsync(
        CreateWorkShiftRequest request,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<WorkShiftItem>> ApproveAvailabilityAsync(
        int availabilityId,
        string approverName,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<DoctorAvailabilityItem>> RejectAvailabilityAsync(
        int availabilityId,
        string reason,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<bool>> ApproveShiftCancelAsync(
        int shiftId,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<WorkShiftItem>> RejectShiftChangeAsync(
        int shiftId,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<bool>> DeleteShiftAsync(
        int shiftId,
        CancellationToken cancellationToken = default);

    // Doctor actions (SCH-01, SCH-05, SCH-07)
    Task<ScheduleOperationResult<DoctorAvailabilityItem>> RegisterAvailabilityAsync(
        RegisterAvailabilityRequest request,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<bool>> CancelAvailabilityAsync(
        int availabilityId,
        CancellationToken cancellationToken = default);

    Task<ScheduleOperationResult<WorkShiftItem>> RequestShiftChangeAsync(
        ShiftChangeRequest request,
        CancellationToken cancellationToken = default);
}
