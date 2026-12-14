using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed partial class ServicesCatalogViewModel : ObservableObject
{
    private readonly IClinicCatalogService _catalogService;
    private readonly Func<ClinicServiceItem?, IReadOnlyList<string>, (ClinicServiceItem? Saved, string? Message)> _openServiceDialog;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<IReadOnlyList<ClinicServiceItem>, string?>? _exportCsv;
    private bool _isInitializingFilters;

    public ServicesCatalogViewModel(
        IClinicCatalogService catalogService,
        Func<ClinicServiceItem?, IReadOnlyList<string>, (ClinicServiceItem? Saved, string? Message)> openServiceDialog,
        Func<string, string, bool>? confirmAction = null,
        Func<IReadOnlyList<ClinicServiceItem>, string?>? exportCsv = null)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        _openServiceDialog = openServiceDialog ?? throw new ArgumentNullException(nameof(openServiceDialog));
        _confirmAction = confirmAction;
        _exportCsv = exportCsv;

        InsuranceFilters =
        [
            new("Tất cả danh mục BHYT", null),
            new("Có hỗ trợ BHYT", true),
            new("Không thuộc BHYT", false)
        ];

        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Đang áp dụng", true),
            new("Ngưng áp dụng", false)
        ];

        CategoryFilters = ["Tất cả loại phân loại"];

        _isInitializingFilters = true;
        _selectedInsuranceFilter = InsuranceFilters[0];
        _selectedStatusFilter = StatusFilters[0];
        _selectedCategoryFilter = CategoryFilters[0];
        _isInitializingFilters = false;

        Services = [];
    }

    public ObservableCollection<ClinicServiceItem> Services { get; }
    public ObservableCollection<string> CategoryFilters { get; }
    public IReadOnlyList<CatalogFilterOption<bool?>> InsuranceFilters { get; }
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
    private string _selectedCategoryFilter = "Tất cả loại phân loại";

    [ObservableProperty]
    private CatalogFilterOption<bool?>? _selectedInsuranceFilter;

    [ObservableProperty]
    private CatalogFilterOption<bool?>? _selectedStatusFilter;

    [ObservableProperty]
    private ClinicServiceOverviewStats _stats = new(0, 0, 0, 0m);

    [ObservableProperty]
    private ClinicServiceItem? _selectedService;

    public string ResultSummaryText => $"Hiển thị {Services.Count} / {Stats.TotalCount} dịch vụ kỹ thuật";
    public bool IsEmpty => !IsLoading && Services.Count == 0;

    partial void OnSelectedCategoryFilterChanged(string value)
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
            var categories = await _catalogService.GetServiceCategoriesAsync();
            SyncCategoryFilters(categories);

            var categoryParam = string.Equals(SelectedCategoryFilter, "Tất cả loại phân loại", StringComparison.Ordinal)
                ? null
                : SelectedCategoryFilter;

            var items = await _catalogService.GetServicesAsync(new ClinicServiceQuery(
                SearchTerm: SearchTerm,
                Category: categoryParam,
                IsInsuranceCoveredFilter: SelectedInsuranceFilter?.Value,
                IsActiveFilter: SelectedStatusFilter?.Value));

            var stats = await _catalogService.GetServiceStatsAsync();

            var prevId = SelectedService?.ServiceId;
            Services.Clear();
            foreach (var item in items)
            {
                Services.Add(item);
            }

            Stats = stats;
            SelectedService = prevId.HasValue
                ? Services.FirstOrDefault(s => s.ServiceId == prevId.Value) ?? Services.FirstOrDefault()
                : Services.FirstOrDefault();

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
    private async Task ClearFiltersAsync()
    {
        _isInitializingFilters = true;
        SearchTerm = string.Empty;
        SelectedCategoryFilter = CategoryFilters[0];
        SelectedInsuranceFilter = InsuranceFilters[0];
        SelectedStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;
        ClearStatus();
        await LoadAsync();
    }

    [RelayCommand]
    private async Task AddServiceAsync()
    {
        var suggested = CategoryFilters.Skip(1).ToList();
        var (saved, message) = _openServiceDialog(null, suggested);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã thêm dịch vụ {saved.Name}.", isError: false);
        await LoadAsync();
        SelectedService = Services.FirstOrDefault(s => s.ServiceId == saved.ServiceId) ?? Services.FirstOrDefault();
    }

    [RelayCommand]
    private async Task EditServiceAsync(ClinicServiceItem? item)
    {
        var target = item ?? SelectedService;
        if (target is null)
        {
            return;
        }

        var suggested = CategoryFilters.Skip(1).ToList();
        var (saved, message) = _openServiceDialog(target, suggested);
        if (saved is null)
        {
            return;
        }

        SetStatus(message ?? $"Đã cập nhật dịch vụ {saved.Name}.", isError: false);
        await LoadAsync();
        SelectedService = Services.FirstOrDefault(s => s.ServiceId == saved.ServiceId) ?? Services.FirstOrDefault();
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(ClinicServiceItem? item)
    {
        var target = item ?? SelectedService;
        if (target is null || IsLoading)
        {
            return;
        }

        var verb = target.IsActive ? "ngưng áp dụng" : "mở áp dụng lại";
        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận đổi trạng thái dịch vụ",
                $"Bạn có chắc chắn muốn {verb} dịch vụ \"{target.Name}\" ({target.Code})?"))
        {
            return;
        }

        try
        {
            var result = await _catalogService.ToggleServiceStatusAsync(target.ServiceId);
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

        if (Services.Count == 0)
        {
            SetStatus("Không có dữ liệu dịch vụ để xuất.", isError: true);
            return;
        }

        try
        {
            var path = _exportCsv(Services.ToList());
            if (!string.IsNullOrWhiteSpace(path))
            {
                SetStatus($"Đã xuất danh mục dịch vụ ra tệp: {path}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void SyncCategoryFilters(IReadOnlyList<string> categories)
    {
        var current = SelectedCategoryFilter;
        _isInitializingFilters = true;
        CategoryFilters.Clear();
        CategoryFilters.Add("Tất cả loại phân loại");
        foreach (var cat in categories)
        {
            CategoryFilters.Add(cat);
        }

        SelectedCategoryFilter = CategoryFilters.Contains(current) ? current : CategoryFilters[0];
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
