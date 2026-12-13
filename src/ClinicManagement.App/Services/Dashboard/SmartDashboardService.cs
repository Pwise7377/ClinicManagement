namespace ClinicManagement.App.Services.Dashboard;

/// <summary>
/// Routes Dashboard analytics queries to <see cref="EfCoreDashboardService"/> whenever SQL Server
/// contains clinical or billing transactions (Visit, Invoice, or Appointment), and falls back cleanly
/// to <see cref="InMemoryDashboardService"/> while SQL Server has no transactional records yet.
/// </summary>
public sealed class SmartDashboardService : IDashboardService
{
    private readonly EfCoreDashboardService _efCoreService;
    private readonly InMemoryDashboardService _fallbackService;
    private volatile bool _useDatabase;
    private volatile bool _checkedOnce;

    public SmartDashboardService(
        EfCoreDashboardService efCoreService,
        InMemoryDashboardService fallbackService)
    {
        _efCoreService = efCoreService ?? throw new ArgumentNullException(nameof(efCoreService));
        _fallbackService = fallbackService ?? throw new ArgumentNullException(nameof(fallbackService));
    }

    public bool IsMockDataSource => !_useDatabase;

    private async Task<IDashboardService> ResolveAsync(CancellationToken cancellationToken)
    {
        if (!_checkedOnce || !_useDatabase)
        {
            _useDatabase = await _efCoreService.HasAnalyticsDatabaseDataAsync(cancellationToken);
            _checkedOnce = true;
        }

        return _useDatabase ? _efCoreService : _fallbackService;
    }

    public async Task<DashboardSnapshot> GetDashboardSnapshotAsync(
        DashboardPeriodKind period,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetDashboardSnapshotAsync(period, cancellationToken);
    }
}
