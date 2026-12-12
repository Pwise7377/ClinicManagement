namespace ClinicManagement.App.Services.Dashboard;

/// <summary>
/// Fullstack contract for the Admin Analytics Dashboard (DSH-01..DSH-06).
/// Branch feature/ui-dashboard provides InMemoryDashboardService;
/// branch feature/dashboard-backend plugs in EfCoreDashboardService + SmartDashboardService without UI changes.
/// </summary>
public interface IDashboardService
{
    bool IsMockDataSource { get; }

    Task<DashboardSnapshot> GetDashboardSnapshotAsync(
        DashboardPeriodKind period,
        CancellationToken cancellationToken = default);
}
