namespace ClinicManagement.App.Services.Finance;

public interface IFinanceService
{
    bool IsMockDataSource { get; }

    // Manual Discount Approvals (INV-03, BR-08, BR-09)
    Task<IReadOnlyList<DiscountApprovalItem>> GetDiscountRequestsAsync(
        DiscountApprovalQuery query,
        CancellationToken cancellationToken = default);

    Task<DiscountApprovalStats> GetDiscountStatsAsync(
        CancellationToken cancellationToken = default);

    Task<FinanceOperationResult<DiscountApprovalItem>> ApproveDiscountAsync(
        DiscountDecisionRequest request,
        CancellationToken cancellationToken = default);

    Task<FinanceOperationResult<DiscountApprovalItem>> RejectDiscountAsync(
        DiscountDecisionRequest request,
        CancellationToken cancellationToken = default);

    // Doctor Monthly Income Report (STF-05, BR-17)
    Task<IReadOnlyList<IncomeSpecialtyOption>> GetSpecialtyOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<DoctorIncomeReportSnapshot> GetDoctorIncomeReportAsync(
        int year,
        int month,
        int? specialtyId = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default);
}
