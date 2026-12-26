using System.Collections.ObjectModel;
using System.Data.Common;
using System.Globalization;
using ClinicManagement.App.Services.MedicalRecords;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.MedicalRecords;

/// <summary>
/// ViewModel cho tab "2. Dịch vụ chỉ định" trong màn Khám bệnh. Tab không có nút lưu riêng:
/// ExaminationViewModel lấy danh sách qua <see cref="GetChangedInputs"/> và lưu cùng hồ sơ khám.
/// </summary>
public partial class VisitServicesTabViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IMedicalRecordService _medicalRecordService;
    private readonly Action _onServicesChanged;

    private IReadOnlyList<OrderableServiceItem> _catalog = [];
    private Dictionary<int, VisitServiceItem> _savedServices = [];
    private bool _isCatalogLoaded;
    private bool _isUpdatingSearchText;

    public VisitServicesTabViewModel(IMedicalRecordService medicalRecordService, Action onServicesChanged)
    {
        _medicalRecordService = medicalRecordService ?? throw new ArgumentNullException(nameof(medicalRecordService));
        _onServicesChanged = onServicesChanged ?? throw new ArgumentNullException(nameof(onServicesChanged));
    }

    public ObservableCollection<OrderableServiceItem> FilteredServices { get; } = [];
    public ObservableCollection<VisitServiceRowViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditServices))]
    [NotifyPropertyChangedFor(nameof(IsServicesReadOnly))]
    [NotifyPropertyChangedFor(nameof(ReadOnlyNotice))]
    [NotifyCanExecuteChangedFor(nameof(AddServiceCommand))]
    private bool _canDoctorEditSession;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditServices))]
    [NotifyPropertyChangedFor(nameof(IsServicesReadOnly))]
    [NotifyPropertyChangedFor(nameof(ReadOnlyNotice))]
    [NotifyCanExecuteChangedFor(nameof(AddServiceCommand))]
    private bool _isLockedByPaidInvoice;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isDropdownOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedService))]
    [NotifyPropertyChangedFor(nameof(SelectedServiceSummary))]
    private OrderableServiceItem? _selectedService;

    [ObservableProperty]
    private string _draftQuantityText = "1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPickerError))]
    private string _pickerError = string.Empty;

    public bool CanEditServices => CanDoctorEditSession && !IsLockedByPaidInvoice;
    public bool IsServicesReadOnly => !CanEditServices;

    public string ReadOnlyNotice => !CanDoctorEditSession
        ? "Hồ sơ thuộc bác sĩ phụ trách khác — bạn chỉ có quyền xem dịch vụ chỉ định (REC-03)."
        : IsLockedByPaidInvoice
            ? "Hóa đơn của lượt khám này đã thanh toán — danh sách dịch vụ được khóa chỉ đọc (BR-09)."
            : string.Empty;

    public bool HasSelectedService => SelectedService is not null;
    public string SelectedServiceSummary => SelectedService is null
        ? string.Empty
        : string.Format(
            ViCulture,
            "{0} • {1} • {2:N0} đ{3}",
            SelectedService.ServiceCode,
            SelectedService.Category,
            GetEffectivePrice(SelectedService),
            SelectedService.IsInsuranceCovered ? " • Thuộc danh mục BHYT" : string.Empty);

    public bool HasPickerError => !string.IsNullOrWhiteSpace(PickerError);
    public bool HasItems => Items.Count > 0;
    public int ItemCount => Items.Count;
    public string TotalDisplay => string.Format(ViCulture, "{0:N0} đ", Items.Sum(i => i.LineTotal));

    public bool HasUnsavedServiceChanges => !VisitServiceRules.IsSame(
        _savedServices.ToDictionary(pair => pair.Key, pair => pair.Value.Quantity),
        Items.ToDictionary(i => i.ServiceId, i => i.Quantity));

    /// <summary>Danh sách gửi kèm khi lưu hồ sơ; null khi bác sĩ không đổi gì so với bản đã lưu.</summary>
    public IReadOnlyList<VisitServiceInput>? GetChangedInputs() =>
        CanEditServices && HasUnsavedServiceChanges
            ? Items.Select(i => new VisitServiceInput(i.ServiceId, i.Quantity)).ToList()
            : null;

    /// <summary>Tải danh mục trước khi gọi <see cref="LoadSession"/> để nhận ra dịch vụ đã ngưng.</summary>
    public async Task LoadCatalogAsync()
    {
        _isCatalogLoaded = false;
        _catalog = [];
        PickerError = string.Empty;
        try
        {
            _catalog = await _medicalRecordService.GetOrderableServicesAsync();
            _isCatalogLoaded = true;
        }
        catch (UnauthorizedAccessException ex)
        {
            PickerError = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            PickerError = "Không thể tải danh mục dịch vụ. Vui lòng quay lại danh sách chờ và mở lại hồ sơ.";
        }

        RebuildFilteredServices(string.Empty);
    }

    public void LoadSession(ExaminationSessionDetail session)
    {
        ArgumentNullException.ThrowIfNull(session);

        CanDoctorEditSession = session.CanCurrentDoctorEdit;
        IsLockedByPaidInvoice = VisitServiceRules.IsPaidInvoice(session.CurrentVisit?.InvoiceStatus);
        _savedServices = (session.CurrentVisit?.Services ?? [])
            .GroupBy(s => s.ServiceId)
            .ToDictionary(g => g.Key, g => g.First() with { Quantity = g.Sum(s => s.Quantity) });

        Items.Clear();
        foreach (var saved in _savedServices.Values)
        {
            Items.Add(CreateRow(saved));
        }

        ResetPicker();
        NotifyListChanged();
    }

    public void ClearSession()
    {
        _savedServices = [];
        Items.Clear();
        CanDoctorEditSession = false;
        IsLockedByPaidInvoice = false;
        PickerError = string.Empty;
        ResetPicker();
        NotifyListChanged();
    }

    public void OpenServiceSuggestions()
    {
        if (!CanEditServices)
        {
            return;
        }

        RebuildFilteredServices(SelectedService is null ? SearchText : string.Empty);
        IsDropdownOpen = FilteredServices.Count > 0;
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_isUpdatingSearchText)
        {
            return;
        }

        PickerError = string.Empty;
        SelectedService = null;
        RebuildFilteredServices(value);
        IsDropdownOpen = FilteredServices.Count > 0;
    }

    partial void OnDraftQuantityTextChanged(string value) => PickerError = string.Empty;

    [RelayCommand]
    private void SelectService(OrderableServiceItem? option)
    {
        if (option is null)
        {
            return;
        }

        SelectedService = option;
        SetSearchTextSilently(option.Name);
        IsDropdownOpen = false;
        PickerError = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanEditServices))]
    private void AddService()
    {
        PickerError = string.Empty;

        var chosen = SelectedService ?? FindTypedService();
        if (chosen is null)
        {
            PickerError = "Vui lòng chọn một dịch vụ từ danh sách gợi ý trước khi thêm.";
            return;
        }

        if (!int.TryParse(DraftQuantityText?.Trim(), out var quantity) ||
            quantity is < 1 or > VisitServiceRules.MaxQuantity)
        {
            PickerError = $"Số lượng phải là số nguyên từ 1 đến {VisitServiceRules.MaxQuantity}.";
            return;
        }

        var existing = Items.FirstOrDefault(i => i.ServiceId == chosen.ServiceId);
        if (existing is not null)
        {
            if (existing.Quantity + quantity > existing.MaxQuantity)
            {
                PickerError = $"\"{existing.ServiceName}\" đang có {existing.Quantity}, thêm {quantity} sẽ vượt mức tối đa {existing.MaxQuantity}.";
                return;
            }

            existing.Quantity += quantity;
        }
        else
        {
            Items.Add(CreateRow(new VisitServiceItem(
                chosen.Name,
                quantity,
                GetEffectivePrice(chosen),
                chosen.ServiceId,
                chosen.ServiceCode,
                chosen.IsInsuranceCovered)));
            HandleListEdited();
        }

        ResetPicker();
    }

    [RelayCommand]
    private void IncrementQuantity(VisitServiceRowViewModel? row)
    {
        if (CanEditServices && row is { CanIncrement: true })
        {
            row.Quantity++;
        }
    }

    [RelayCommand]
    private void DecrementQuantity(VisitServiceRowViewModel? row)
    {
        if (CanEditServices && row is { CanDecrement: true })
        {
            row.Quantity--;
        }
    }

    [RelayCommand]
    private void RemoveItem(VisitServiceRowViewModel? row)
    {
        if (!CanEditServices || row is null || !Items.Remove(row))
        {
            return;
        }

        for (var i = 0; i < Items.Count; i++)
        {
            Items[i].Index = i + 1;
        }

        HandleListEdited();
    }

    private VisitServiceRowViewModel CreateRow(VisitServiceItem item)
    {
        var catalogItem = _catalog.FirstOrDefault(s => s.ServiceId == item.ServiceId);
        var isDiscontinued = _isCatalogLoaded && catalogItem is null;
        return new VisitServiceRowViewModel(
            Items.Count + 1,
            item,
            catalogItem?.Category ?? string.Empty,
            isDiscontinued ? item.Quantity : VisitServiceRules.MaxQuantity,
            isDiscontinued,
            HandleListEdited);
    }

    // Dòng đã lưu giữ giá chốt, kể cả khi bác sĩ xóa rồi thêm lại trước khi lưu.
    private decimal GetEffectivePrice(OrderableServiceItem service) =>
        _savedServices.TryGetValue(service.ServiceId, out var saved) ? saved.UnitPrice : service.Price;

    private OrderableServiceItem? FindTypedService()
    {
        var term = SearchText.Trim();
        if (term.Length == 0)
        {
            return null;
        }

        return FilteredServices.FirstOrDefault(s =>
                   string.Equals(s.Name, term, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s.ServiceCode, term, StringComparison.OrdinalIgnoreCase))
               ?? (FilteredServices.Count == 1 ? FilteredServices[0] : null);
    }

    private void RebuildFilteredServices(string keyword)
    {
        var term = keyword.Trim();
        FilteredServices.Clear();
        foreach (var service in _catalog.Where(s =>
                     s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     s.ServiceCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     s.Category.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            FilteredServices.Add(service);
        }
    }

    private void ResetPicker()
    {
        SelectedService = null;
        SetSearchTextSilently(string.Empty);
        IsDropdownOpen = false;
        RebuildFilteredServices(string.Empty);
        if (DraftQuantityText != "1")
        {
            DraftQuantityText = "1";
        }
    }

    private void SetSearchTextSilently(string value)
    {
        _isUpdatingSearchText = true;
        try
        {
            SearchText = value;
        }
        finally
        {
            _isUpdatingSearchText = false;
        }
    }

    private void HandleListEdited()
    {
        NotifyListChanged();
        _onServicesChanged();
    }

    private void NotifyListChanged()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(ItemCount));
        OnPropertyChanged(nameof(TotalDisplay));
    }
}
