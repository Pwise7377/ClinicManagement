namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// Routes prescription operations to <see cref="EfCorePrescriptionService"/> whenever SQL Server
/// contains Appointment/Visit data (staying strictly synchronized with SmartMedicalRecordService),
/// and falls back cleanly to <see cref="InMemoryPrescriptionService"/> while SQL Server has no
/// seeded clinical records yet.
/// </summary>
public sealed class SmartPrescriptionService : IPrescriptionService
{
    private readonly EfCorePrescriptionService _efCoreService;
    private readonly InMemoryPrescriptionService _fallbackService;
    private volatile bool _useDatabase;
    private volatile bool _checkedOnce;

    public SmartPrescriptionService(
        EfCorePrescriptionService efCoreService,
        InMemoryPrescriptionService fallbackService)
    {
        _efCoreService = efCoreService ?? throw new ArgumentNullException(nameof(efCoreService));
        _fallbackService = fallbackService ?? throw new ArgumentNullException(nameof(fallbackService));
    }

    public bool IsMockDataSource => !_useDatabase;

    private async Task<IPrescriptionService> ResolveAsync(CancellationToken cancellationToken)
    {
        if (!_checkedOnce || !_useDatabase)
        {
            _useDatabase = await _efCoreService.HasClinicalDatabaseDataAsync(cancellationToken);
            _checkedOnce = true;
        }

        return _useDatabase ? _efCoreService : _fallbackService;
    }

    public async Task<IReadOnlyList<MedicineCatalogItem>> SearchMedicinesAsync(
        string? keyword,
        bool onlyInStock = false,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.SearchMedicinesAsync(keyword, onlyInStock, cancellationToken);
    }

    public async Task<PrescriptionDetailModel?> GetPrescriptionByAppointmentAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.GetPrescriptionByAppointmentAsync(appointmentId, cancellationToken);
    }

    public async Task<SavePrescriptionResult> SavePrescriptionAsync(
        SavePrescriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        var service = await ResolveAsync(cancellationToken);
        return await service.SavePrescriptionAsync(request, cancellationToken);
    }
}
