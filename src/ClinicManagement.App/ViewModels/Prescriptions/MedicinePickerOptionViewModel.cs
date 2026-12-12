using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;

namespace ClinicManagement.App.ViewModels.Prescriptions;

/// <summary>
/// Display wrapper for each medicine in the searchable prescription picker dropdown,
/// surfacing real-time stock status, BHYT coverage, and deterministic allergy warnings (RX-02, RX-06).
/// </summary>
public sealed class MedicinePickerOptionViewModel
{
    public MedicinePickerOptionViewModel(
        MedicineCatalogItem model,
        IReadOnlyList<PatientAllergyInput>? patientAllergies)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));

        var allergyMatch = AllergyConflictDetector.Check(model.Name, model.ActiveIngredient, patientAllergies);
        HasAllergyConflict = allergyMatch.HasConflict;
        AllergyWarningText = allergyMatch.HasConflict
            ? $"Dị ứng: {allergyMatch.MatchedAllergyIngredient}"
            : string.Empty;
        AllergyTooltip = allergyMatch.Reason;
    }

    public MedicineCatalogItem Model { get; }

    public int MedicineId => Model.MedicineId;
    public string Name => Model.Name;
    public string ActiveIngredient => Model.ActiveIngredient;
    public string Unit => Model.Unit;
    public decimal Price => Model.Price;
    public int StockQuantity => Model.StockQuantity;
    public bool IsInsuranceCovered => Model.IsInsuranceCovered;
    public string DefaultDosage => Model.DefaultDosage;

    public bool HasAllergyConflict { get; }
    public string AllergyWarningText { get; }
    public string AllergyTooltip { get; }

    public bool IsOutOfStock => StockQuantity <= 0;
    public bool IsLowStock => StockQuantity is > 0 and <= 20;

    public string PriceDisplay => $"{Price:N0} đ / {Unit}";

    public string StockBadgeText => StockQuantity switch
    {
        <= 0 => "Hết hàng",
        <= 20 => $"Sắp hết: {StockQuantity} {Unit}",
        _ => $"Tồn: {StockQuantity} {Unit}"
    };
}
