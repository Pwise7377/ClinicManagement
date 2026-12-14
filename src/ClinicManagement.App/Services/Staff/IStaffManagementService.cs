namespace ClinicManagement.App.Services.Staff;

public interface IStaffManagementService
{
    bool IsMockDataSource { get; }

    Task<IReadOnlyList<StaffSpecialtyOption>> GetSpecialtyOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LinkableAccountOption>> GetLinkableAccountsAsync(
        string requiredRole,
        int? includeAccountId = null,
        CancellationToken cancellationToken = default);

    Task<StaffOverviewStats> GetOverviewStatsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DoctorListItem>> GetDoctorsAsync(
        DoctorQuery query,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<DoctorListItem>> SaveDoctorAsync(
        DoctorSaveRequest request,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<DoctorListItem>> ToggleDoctorStatusAsync(
        int doctorId,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<DoctorListItem>> LinkDoctorAccountAsync(
        int doctorId,
        int? accountId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffMemberListItem>> GetStaffMembersAsync(
        StaffMemberQuery query,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<StaffMemberListItem>> SaveStaffMemberAsync(
        StaffMemberSaveRequest request,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<StaffMemberListItem>> ToggleStaffMemberStatusAsync(
        int staffId,
        CancellationToken cancellationToken = default);

    Task<StaffOperationResult<StaffMemberListItem>> LinkStaffAccountAsync(
        int staffId,
        int? accountId,
        CancellationToken cancellationToken = default);
}
