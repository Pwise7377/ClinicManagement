using System.Collections.ObjectModel;
using System.Globalization;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed partial class MedicinesCatalogViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IClinicCatalogService _catalogService;
    private readonly Func<MedicineInventoryItem?, IReadOnlyList<string>, (MedicineInventoryItem? Saved, string? Message)> _openMedicineDialog;
    private readonly Func<MedicineInventoryItem, (MedicineInventoryItem? Saved, string? Message)> _openStockInDialog;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<IReadOnlyList<MedicineInventoryItem>, string?>? _exportCsv;
    private bool _isInitializingFilters;

    public MedicinesCatalogViewModel(
        IClinicCatalogService catalogService,
        Func<MedicineInventoryItem?, IReadOnlyList<string>, (MedicineInventoryItem? Saved, string? Message)> openMedicineDialog,
        Func<MedicineInventoryItem, (MedicineInventoryItem? Saved, string? Message)> openStockInDialog,
        Func<string, string, bool>? confirmAction = null,
        Func<IReadOnlyList<MedicineInventoryItem>, string?>? exportCsv = null)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        _openMedicineDialog = openMedicineDialog ?? throw new ArgumentNullException(nameof(openMedicineDialog));
        _openStockInDialog = openStockInDialog ?? throw new ArgumentNullException(nameof(openStockInDialog));
        _confirmAction = confirmAction;
        _exportCsv = exportCsv;

        UnitFilters = ["Tất cả ĐVT"];

        InsuranceFilters =
        [
            new("Tất cả BHYT", null),
            new("Có BHYT", true),
            new("Không BHYT", false)
        ];

        StockFilters =
        [
            new("Tất cả tồn kho", MedicineStockFilter.All),
            new("Sắp hết & Hết hàng", MedicineStockFilter.LowOrOut),
            new("Hết hàng (0)", MedicineStockFilter.OutOfStock),
            new("Còn đủ hàng", MedicineStockFilter.InStock)
        ];

        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Đang sử dụng", true),
            new("Ngưng sử dụng", false)
        ];

        _isInitializingFilters = true;
        _selectedUnitFilter = UnitFilters[0];
        _selectedInsuranceFilter = InsuranceFilters[0];
        _selectedStockFilter = StockFilters[0];
        _selectedStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;

        Medicines = [];
    }

    public ObservableCollection<MedicineInventoryItem> Medicines { get; }
    public ObservableCollection<string> UnitFilters { get; }
    public IReadOnlyList<CatalogFilterOption<bool?>> InsuranceFilters { get; }
    public IReadOnlyList<CatalogFilterOption<MedicineStockFilter>> StockFilters { get; }
    public IReadOnlyList<CatalogFilterOption<bool?>> StatusFilters { get; }

    public bool IsMockDataSource => _catalogService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private string _selectedUnitFilter = "Tất cả ĐVT";

    [ObservableProperty]
    private CatalogFilterOption<bool?>? _selectedInsuranceFilter;

    [ObservableProperty]
    private CatalogFilterOption<MedicineStockFilter>? _selectedStockFilter;

    [ObservableProperty]
    private CatalogFilterOption<bool?>? _selectedStatusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStockAlerts))]
    [NotifyPropertyChangedFor(nameof(AlertBannerText))]
    private MedicineOverviewStats _stats = new(0, 0, 0, 0, 0m);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenStockInSelectedCommand))]
    private MedicineInventoryItem? _selectedMedicine;

    public bool HasStockAlerts => Stats.AlertCount > 0;
    public string AlertBannerText => $"{Stats.AlertCount} thuốc cần nhập thêm";
    public string ResultSummaryText => $"Hiển thị {Medicines.Count} / {Stats.TotalCount} thuốc · Giá trị lọc: {string.Format(ViCulture, "{0:N0} đ", Medicines.Sum(m => m.InventoryValue))}";
    public bool IsEmpty => !IsLoading && Medicines.Count == 0;
    private bool CanOpenStockInSelected => SelectedMedicine is not null;

    partial void OnSelectedUnitFilterChanged(string value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadAsync();
        }
    }

    partial void OnSelectedInsuranceFilterChanged(CatalogFilterOption<bool?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadAsync();
        }
    }

    partial void OnSelectedStockFilterChanged(CatalogFilterOption<MedicineStockFilter>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadAsync();
        }
    }

    partial void OnSelectedStatusFilterChanged(CatalogFilterOption<bool?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadAsync();
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var units = await _catalogService.GetMedicineUnitsAsync();
            SyncUnitFilters(units);

            var unitParam = string.Equals(SelectedUnitFilter, "Tất cả ĐVT", StringComparison.Ordinal)
                ? null
                : SelectedUnitFilter;

            var items = await _catalogService.GetMedicinesAsync(new MedicineCatalogQuery(
                SearchTerm: SearchTerm,
                UnitFilter: unitParam,
                IsInsuranceCoveredFilter: SelectedInsuranceFilter?.Value,
                StockFilter: SelectedStockFilter?.Value ?? MedicineStockFilter.All,
                IsActiveFilter: SelectedStatusFilter?.Value));

            var stats = await _catalogService.GetMedicineStatsAsync();

            var prevId = SelectedMedicine?.MedicineId;
            Medicines.Clear();
            foreach (var item in items)
            {
                Medicines.Add(item);
            }

            Stats = stats;
            SelectedMedicine = prevId.HasValue
                ? Medicines.FirstOrDefault(m => m.MedicineId == prevId.Value) ?? Medicines.FirstOrDefault()
                : Medicines.FirstOrDefault();

            OnPropertyChanged(nameof(ResultSummaryText));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        await LoadAsync();
    }

    [RelayCommand]
    private async Task FilterLowStockAsync()
    {
        _isInitializingFilters = true;
        SelectedStockFilter = StockFilters[1];
        SelectedStatusFilter = StatusFilters[1];
        _isInitializingFilters = false;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        _isInitializingFilters = true;
        SearchTerm = string.Empty;
        SelectedUnitFilter = UnitFilters[0];
        SelectedInsuranceFilter = InsuranceFilters[0];
        SelectedStockFilter = StockFilters[0];
        SelectedStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;
        ClearStatus();
        await LoadAsync();
    }

    [RelayCommand]
    private async Task AddMedicineAsync()
    {
        var units = UnitFilters.Skip(1).ToList();
        var (saved, message) = _openMedicineDialog(null, units);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã thêm thuốc {saved.Name}.", isError: false);
        await LoadAsync();
        SelectedMedicine = Medicines.FirstOrDefault(m => m.MedicineId == saved.MedicineId) ?? Medicines.FirstOrDefault();
    }

    [RelayCommand]
    private async Task EditMedicineAsync(MedicineInventoryItem? item)
    {
        var target = item ?? SelectedMedicine;
        if (target is null)
        {
            return;
        }

        var units = UnitFilters.Skip(1).ToList();
        var (saved, message) = _openMedicineDialog(target, units);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã cập nhật thuốc {saved.Name}.", isError: false);
        await LoadAsync();
        SelectedMedicine = Medicines.FirstOrDefault(m => m.MedicineId == saved.MedicineId) ?? Medicines.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanOpenStockInSelected))]
    private async Task OpenStockInSelectedAsync()
    {
        await StockInAsync(SelectedMedicine);
    }

    [RelayCommand]
    private async Task StockInAsync(MedicineInventoryItem? item)
    {
        var target = item ?? SelectedMedicine;
        if (target is null)
        {
            return;
        }

        var (saved, message) = _openStockInDialog(target);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã nhập kho thuốc {saved.Name}.", isError: false);
        await LoadAsync();
        SelectedMedicine = Medicines.FirstOrDefault(m => m.MedicineId == saved.MedicineId) ?? Medicines.FirstOrDefault();
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(MedicineInventoryItem? item)
    {
        var target = item ?? SelectedMedicine;
        if (target is null || IsLoading)
        {
            return;
        }

        var verb = target.IsActive ? "ngưng sử dụng" : "kích hoạt lại";
        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận đổi trạng thái thuốc",
                $"Bạn có chắc chắn muốn {verb} thuốc \"{target.Name}\" ({target.Code})?"))
        {
            return;
        }

        try
        {
            var result = await _catalogService.ToggleMedicineStatusAsync(target.MedicineId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private void ExportExcel()
    {
        if (_exportCsv is null)
        {
            SetStatus("Chức năng xuất CSV chưa được kết nối trong chế độ xem thử.", isError: true);
            return;
        }

        if (Medicines.Count == 0)
        {
            SetStatus("Không có dữ liệu thuốc để xuất.", isError: true);
            return;
        }

        try
        {
            var path = _exportCsv(Medicines.ToList());
            if (!string.IsNullOrWhiteSpace(path))
            {
                SetStatus($"Đã xuất danh mục thuốc & tồn kho ra tệp: {path}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void SyncUnitFilters(IReadOnlyList<string> units)
    {
        var current = SelectedUnitFilter;
        _isInitializingFilters = true;
        UnitFilters.Clear();
        UnitFilters.Add("Tất cả ĐVT");
        foreach (var u in units)
        {
            UnitFilters.Add(u);
        }

        SelectedUnitFilter = UnitFilters.Contains(current) ? current : UnitFilters[0];
        _isInitializingFilters = false;
    }

    private void SetStatus(string message, bool isError)
    {
        IsError = isError;
        StatusMessage = message;
    }

    private void ClearStatus()
    {
        IsError = false;
        StatusMessage = string.Empty;
    }
}
