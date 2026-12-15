using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed partial class StockInViewModel : ObservableObject
{
    private readonly IClinicCatalogService _catalogService;
    private readonly Action<MedicineInventoryItem, string> _onSaved;

    public StockInViewModel(
        IClinicCatalogService catalogService,
        MedicineInventoryItem medicine,
        Action<MedicineInventoryItem, string> onSaved)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        Medicine = medicine ?? throw new ArgumentNullException(nameof(medicine));
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));

        History = new ObservableCollection<StockEntryRecord>(medicine.StockHistory);
        ReceivedDate = DateTime.Today;
        QuantityText = medicine.LowStockThreshold > 0
            ? Math.Max(50, medicine.LowStockThreshold * 2).ToString()
            : "50";
    }

    public MedicineInventoryItem Medicine { get; }
    public ObservableCollection<StockEntryRecord> History { get; }

    public string DialogTitle => $"Nhập kho thuốc — {Medicine.Code}";
    public string MedicineSubtitle => string.IsNullOrWhiteSpace(Medicine.ActiveIngredient)
        ? $"Đơn vị tính: {Medicine.Unit} · Đơn giá: {Medicine.PriceDisplay}"
        : $"{Medicine.ActiveIngredient} · ĐVT: {Medicine.Unit}";
    public string CurrentStockDisplay => $"{Medicine.StockQuantity:N0} {Medicine.Unit}";
    public bool HasHistory => History.Count > 0;
    public bool IsHistoryEmpty => History.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectedStockDisplay))]
    private string _quantityText = "50";

    [ObservableProperty]
    private DateTime? _receivedDate;

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    private string _quantityError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    public string ProjectedStockDisplay
    {
        get
        {
            if (int.TryParse(QuantityText?.Trim(), out var qty) && qty > 0)
            {
                return $"{Medicine.StockQuantity + qty:N0} {Medicine.Unit}";
            }

            return $"{Medicine.StockQuantity:N0} {Medicine.Unit}";
        }
    }

    [RelayCommand]
    private async Task ConfirmStockInAsync()
    {
        if (IsSaving)
        {
            return;
        }

        QuantityError = string.Empty;
        FormError = string.Empty;

        if (!int.TryParse(QuantityText?.Trim(), out var quantity) || quantity <= 0)
        {
            QuantityError = "Số lượng nhập kho phải là số nguyên lớn hơn 0.";
            return;
        }

        var receivedAt = (ReceivedDate ?? DateTime.Today).Date.Add(DateTime.Now.TimeOfDay);

        IsSaving = true;
        try
        {
            var result = await _catalogService.AddStockEntryAsync(new StockInRequest(
                MedicineId: Medicine.MedicineId,
                Quantity: quantity,
                ReceivedAt: receivedAt,
                Note: Note.Trim()));

            if (!result.Succeeded || result.Data is null)
            {
                FormError = result.Message;
                return;
            }

            _onSaved(result.Data, result.Message);
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }
}
