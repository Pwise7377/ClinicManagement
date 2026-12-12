namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// Fullstack contract for medicine lookup, prescription drafting/saving, allergy checks,
/// and atomic stock deduction (RX-01..RX-06, BR-03, BR-05, BR-09).
/// Branch feature/ui-prescriptions provides InMemoryPrescriptionService;
/// branch feature/prescriptions-backend plugs in EfCorePrescriptionService without UI changes.
/// </summary>
public interface IPrescriptionService
{
    bool IsMockDataSource { get; }

    Task<IReadOnlyList<MedicineCatalogItem>> SearchMedicinesAsync(
        string? keyword,
        bool onlyInStock = false,
        CancellationToken cancellationToken = default);

    Task<PrescriptionDetailModel?> GetPrescriptionByAppointmentAsync(
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<SavePrescriptionResult> SavePrescriptionAsync(
        SavePrescriptionRequest request,
        CancellationToken cancellationToken = default);
}
