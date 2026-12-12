using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Prescriptions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClinicManagement.App.ViewModels.Prescriptions;

/// <summary>
/// Interactive row ViewModel for a prescribed medicine line item (RX-01, RX-02, RX-06).
/// Supports inline quantity stepper, inline dosage editing, live subtotal calculation,
/// and dedicated non-overlapping alert banners for allergy conflicts and stock overflow.
/// </summary>
public partial class PrescriptionItemRowViewModel : ObservableObject
{
    private readonly Action _onChanged;

    public PrescriptionItemRowViewModel(
        int index,
        int medicineId,
        string medicineName,
        string activeIngredient,
        string unit,
        decimal unitPrice,
        int availableStock,
        bool isInsuranceCovered,
        int quantity,
        string dosage,
        IReadOnlyList<PatientAllergyInput>? patientAllergies,
        Action onChanged)
    {
        _index = index;
        MedicineId = medicineId;
        MedicineName = medicineName;
        ActiveIngredient = activeIngredient;
        Unit = unit;
        UnitPrice = unitPrice;
        AvailableStock = availableStock;
        IsInsuranceCovered = isInsuranceCovered;
        _quantity = Math.Max(1, quantity);
        _dosage = dosage ?? string.Empty;
        _onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));

        var allergyMatch = AllergyConflictDetector.Check(medicineName, activeIngredient, patientAllergies);
        HasAllergyConflict = allergyMatch.HasConflict;
        MatchedAllergyIngredient = allergyMatch.MatchedAllergyIngredient;
        AllergyConflictMessage = allergyMatch.HasConflict
            ? $"NGUY HIỂM — CẢNH BÁO DỊ ỨNG (RX-06): {allergyMatch.Reason} Tuyệt đối cân nhắc gỡ bỏ hoặc đổi thuốc thay thế!"
            : string.Empty;
    }

    public int MedicineId { get; }
    public string MedicineName { get; }
    public string ActiveIngredient { get; }
    public string Unit { get; }
    public decimal UnitPrice { get; }
    public int AvailableStock { get; }
    public bool IsInsuranceCovered { get; }

    public bool HasAllergyConflict { get; }
    public string MatchedAllergyIngredient { get; }
    public string AllergyConflictMessage { get; }

    [ObservableProperty]
    private int _index;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalDisplay))]
    [NotifyPropertyChangedFor(nameof(IsStockExceeded))]
    [NotifyPropertyChangedFor(nameof(StockExceededMessage))]
    [NotifyPropertyChangedFor(nameof(HasAnyIssue))]
    [NotifyPropertyChangedFor(nameof(StockSummaryText))]
    [NotifyPropertyChangedFor(nameof(CanClampStock))]
    [NotifyPropertyChangedFor(nameof(ClampStockButtonLabel))]
    [NotifyPropertyChangedFor(nameof(CanDecrement))]
    private int _quantity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDosageMissing))]
    private string _dosage = string.Empty;

    public decimal LineTotal => Quantity * UnitPrice;
    public string UnitPriceDisplay => $"{UnitPrice:N0} đ / {Unit}";
    public string LineTotalDisplay => $"{LineTotal:N0} đ";

    public bool IsStockExceeded => Quantity > AvailableStock;
    public bool IsDosageMissing => string.IsNullOrWhiteSpace(Dosage);
    public bool HasAnyIssue => HasAllergyConflict || IsStockExceeded;
    public bool CanDecrement => Quantity > 1;
    public bool CanClampStock => IsStockExceeded && AvailableStock > 0;
    public string ClampStockButtonLabel => $"Giảm về tối đa ({AvailableStock})";

    public string StockSummaryText => IsStockExceeded
        ? AvailableStock <= 0
            ? "Hết tồn kho!"
            : $"Tồn: {AvailableStock} — Vượt kho!"
        : $"Tồn: {AvailableStock} {Unit}";

    public string StockExceededMessage => !IsStockExceeded
        ? string.Empty
        : AvailableStock <= 0
            ? $"HẾT TỒN KHO (RX-02): Thuốc \"{MedicineName}\" hiện hết tồn trong kho — vui lòng gỡ khỏi đơn."
            : $"VƯỢT TỒN KHO (RX-02): Số lượng kê ({Quantity} {Unit}) vượt quá tồn kho thực tế ({AvailableStock} {Unit}). Vui lòng giảm số lượng.";

    partial void OnQuantityChanged(int value)
    {
        if (value < 1)
        {
            Quantity = 1;
            return;
        }

        _onChanged();
    }

    partial void OnDosageChanged(string value) => _onChanged();

    public void Increment() => Quantity += 1;

    public void Decrement()
    {
        if (Quantity > 1)
        {
            Quantity -= 1;
        }
    }

    public void ClampToAvailableStock()
    {
        if (AvailableStock > 0 && Quantity > AvailableStock)
        {
            Quantity = AvailableStock;
        }
    }

    public PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine ToPrintableLine() => new(
        Index,
        MedicineName,
        ActiveIngredient,
        Quantity,
        Unit,
        UnitPrice,
        IsInsuranceCovered,
        Dosage.Trim());
}
