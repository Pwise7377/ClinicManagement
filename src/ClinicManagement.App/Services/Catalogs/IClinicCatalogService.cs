namespace ClinicManagement.App.Services.Catalogs;

public interface IClinicCatalogService
{
    bool IsMockDataSource { get; }

    // Specialties (SPC-01..04)
    Task<IReadOnlyList<SpecialtyItem>> GetSpecialtiesAsync(
        SpecialtyQuery query,
        CancellationToken cancellationToken = default);

    Task<SpecialtyOverviewStats> GetSpecialtyStatsAsync(
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<SpecialtyItem>> SaveSpecialtyAsync(
        SpecialtySaveRequest request,
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<SpecialtyItem>> ToggleSpecialtyStatusAsync(
        int specialtyId,
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<bool>> DeleteSpecialtyAsync(
        int specialtyId,
        CancellationToken cancellationToken = default);

    // Clinic Technical Services (INV-10)
    Task<IReadOnlyList<ClinicServiceItem>> GetServicesAsync(
        ClinicServiceQuery query,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetServiceCategoriesAsync(
        CancellationToken cancellationToken = default);

    Task<ClinicServiceOverviewStats> GetServiceStatsAsync(
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<ClinicServiceItem>> SaveServiceAsync(
        ClinicServiceSaveRequest request,
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<ClinicServiceItem>> ToggleServiceStatusAsync(
        int serviceId,
        CancellationToken cancellationToken = default);

    // Medicines & Inventory (MED-01..04)
    Task<IReadOnlyList<MedicineInventoryItem>> GetMedicinesAsync(
        MedicineCatalogQuery query,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetMedicineUnitsAsync(
        CancellationToken cancellationToken = default);

    Task<MedicineOverviewStats> GetMedicineStatsAsync(
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<MedicineInventoryItem>> SaveMedicineAsync(
        MedicineSaveRequest request,
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<MedicineInventoryItem>> ToggleMedicineStatusAsync(
        int medicineId,
        CancellationToken cancellationToken = default);

    Task<CatalogOperationResult<MedicineInventoryItem>> AddStockEntryAsync(
        StockInRequest request,
        CancellationToken cancellationToken = default);
}
