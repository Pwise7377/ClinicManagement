using System.Globalization;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed partial class MedicineFormViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IClinicCatalogService _catalogService;
    private readonly int? _editingMedicineId;
    private readonly Action<MedicineInventoryItem, string> _onSaved;

    public MedicineFormViewModel(
        IClinicCatalogService catalogService,
        MedicineInventoryItem? existing,
        IReadOnlyList<string> suggestedUnits,
        Action<MedicineInventoryItem, string> onSaved)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
        _editingMedicineId = existing?.MedicineId;

        var unitSet = new List<string> { "Viên", "Hộp", "Chai", "Tuýp", "Ống", "Gói", "Lọ" };
        foreach (var unit in suggestedUnits)
        {
            if (!string.IsNullOrWhiteSpace(unit) && !unitSet.Contains(unit, StringComparer.OrdinalIgnoreCase))
            {
                unitSet.Add(unit);
            }
        }

        UnitSuggestions = unitSet;
        IsEditMode = existing is not null;

        if (existing is not null)
        {
            DialogTitle = $"Chỉnh sửa thông tin thuốc — {existing.Code}";
            CodeDisplay = existing.Code;
            Name = existing.Name;
            ActiveIngredient = existing.ActiveIngredient;
            Unit = existing.Unit;
            PriceText = ((long)Math.Round(existing.Price, 0)).ToString(CultureInfo.InvariantCulture);
            InitialStockText = existing.StockQuantity.ToString(CultureInfo.InvariantCulture);
            LowStockThresholdText = existing.LowStockThreshold.ToString(CultureInfo.InvariantCulture);
            IsInsuranceCovered = existing.IsInsuranceCovered;
            IsActive = existing.IsActive;
        }
        else
        {
            DialogTitle = "Thêm thuốc mới vào danh mục";
            CodeDisplay = "Tự động tạo (THxx)";
            Unit = "Viên";
            PriceText = "5000";
            InitialStockText = "100";
            LowStockThresholdText = "30";
            IsInsuranceCovered = true;
            IsActive = true;
        }
    }

    public string DialogTitle { get; }
    public string CodeDisplay { get; }
    public bool IsEditMode { get; }
    public bool IsCreateMode => !IsEditMode;
    public IReadOnlyList<string> UnitSuggestions { get; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _activeIngredient = string.Empty;

    [ObservableProperty]
    private string _unit = "Viên";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricePreview))]
    private string _priceText = string.Empty;

    [ObservableProperty]
    private string _initialStockText = "0";

    [ObservableProperty]
    private string _lowStockThresholdText = "30";

    [ObservableProperty]
    private bool _isInsuranceCovered;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _nameError = string.Empty;

    [ObservableProperty]
    private string _unitError = string.Empty;

    [ObservableProperty]
    private string _priceError = string.Empty;

    [ObservableProperty]
    private string _stockError = string.Empty;

    [ObservableProperty]
    private string _thresholdError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    public string StockFieldLabel => IsEditMode ? "TỒN KHO HIỆN TẠI (CHỈ ĐỌC)" : "TỒN KHO BAN ĐẦU";

    public string PricePreview
    {
        get
        {
            if (TryParseMoney(PriceText, out var amount) && amount >= 0)
            {
                var unitSuffix = string.IsNullOrWhiteSpace(Unit) ? "đơn vị" : Unit.Trim().ToLowerInvariant();
                return string.Format(ViCulture, "Hiển thị: {0:N0} VNĐ / {1}", amount, unitSuffix);
            }

            return "Nhập đơn giá hợp lệ (VD: 5000)";
        }
    }

    partial void OnUnitChanged(string value)
    {
        OnPropertyChanged(nameof(PricePreview));
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        NameError = string.Empty;
        UnitError = string.Empty;
        PriceError = string.Empty;
        StockError = string.Empty;
        ThresholdError = string.Empty;
        FormError = string.Empty;

        var valid = true;
        if (string.IsNullOrWhiteSpace(Name))
        {
            NameError = "Vui lòng nhập tên thuốc.";
            valid = false;
        }

        if (string.IsNullOrWhiteSpace(Unit))
        {
            UnitError = "Vui lòng chọn hoặc nhập đơn vị tính.";
            valid = false;
        }

        if (!TryParseMoney(PriceText, out var price) || price < 0)
        {
            PriceError = "Đơn giá thuốc phải là số hợp lệ lớn hơn hoặc bằng 0.";
            valid = false;
        }

        var initialStock = 0;
        if (IsCreateMode && (!int.TryParse(InitialStockText?.Trim(), out initialStock) || initialStock < 0))
        {
            StockError = "Số lượng tồn ban đầu phải là số nguyên không âm.";
            valid = false;
        }

        if (!int.TryParse(LowStockThresholdText?.Trim(), out var threshold) || threshold < 0)
        {
            ThresholdError = "Ngưỡng cảnh báo tồn kho phải là số nguyên không âm.";
            valid = false;
        }

        if (!valid)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _catalogService.SaveMedicineAsync(new MedicineSaveRequest(
                MedicineId: _editingMedicineId,
                Name: Name.Trim(),
                ActiveIngredient: ActiveIngredient.Trim(),
                Unit: Unit.Trim(),
                Price: price,
                InitialStockQuantity: initialStock,
                LowStockThreshold: threshold,
                IsInsuranceCovered: IsInsuranceCovered,
                IsActive: IsActive));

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

    private static bool TryParseMoney(string? raw, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Replace(".", string.Empty, StringComparison.Ordinal)
                         .Replace(",", string.Empty, StringComparison.Ordinal)
                         .Replace(" ", string.Empty, StringComparison.Ordinal)
                         .Replace("đ", string.Empty, StringComparison.OrdinalIgnoreCase)
                         .Replace("vnđ", string.Empty, StringComparison.OrdinalIgnoreCase);

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }
}
