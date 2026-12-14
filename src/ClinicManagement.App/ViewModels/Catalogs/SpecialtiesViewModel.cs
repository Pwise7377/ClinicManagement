using System.Collections.ObjectModel;
using System.Globalization;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed record CatalogFilterOption<T>(string Label, T Value);

public sealed partial class SpecialtiesViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IClinicCatalogService _catalogService;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<IReadOnlyList<SpecialtyItem>, string?>? _exportCsv;
    private bool _isInitializingFilters;

    public SpecialtiesViewModel(
        IClinicCatalogService catalogService,
        Func<string, string, bool>? confirmAction = null,
        Func<IReadOnlyList<SpecialtyItem>, string?>? exportCsv = null)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        _confirmAction = confirmAction;
        _exportCsv = exportCsv;

        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Đang hoạt động", true),
            new("Ngưng sử dụng", false)
        ];

        _isInitializingFilters = true;
        _selectedStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;

        Specialties = [];
    }

    public ObservableCollection<SpecialtyItem> Specialties { get; }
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
    private CatalogFilterOption<bool?>? _selectedStatusFilter;

    [ObservableProperty]
    private SpecialtyOverviewStats _stats = new(0, 0, 0, 0, 0m);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(FormHeaderTitle))]
    [NotifyPropertyChangedFor(nameof(FormModeBadge))]
    [NotifyPropertyChangedFor(nameof(CanDeleteCurrent))]
    [NotifyPropertyChangedFor(nameof(DeleteButtonTooltip))]
    [NotifyPropertyChangedFor(nameof(CurrentIntegrityNotice))]
    [NotifyPropertyChangedFor(nameof(CurrentDoctorCountDisplay))]
    [NotifyPropertyChangedFor(nameof(CurrentVisitCountDisplay))]
    [NotifyPropertyChangedFor(nameof(ShowLinkedStats))]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedCommand))]
    private SpecialtyItem? _selectedSpecialty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormHeaderTitle))]
    [NotifyPropertyChangedFor(nameof(FormModeBadge))]
    [NotifyPropertyChangedFor(nameof(CanDeleteCurrent))]
    [NotifyPropertyChangedFor(nameof(DeleteButtonTooltip))]
    [NotifyPropertyChangedFor(nameof(CurrentIntegrityNotice))]
    [NotifyPropertyChangedFor(nameof(CurrentDoctorCountDisplay))]
    [NotifyPropertyChangedFor(nameof(CurrentVisitCountDisplay))]
    [NotifyPropertyChangedFor(nameof(ShowLinkedStats))]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedCommand))]
    private bool _isCreatingNew;

    [ObservableProperty]
    private string _formCode = "Tự động tạo";

    [ObservableProperty]
    private string _formName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormFeePreview))]
    private string _formFeeText = "150000";

    [ObservableProperty]
    private string _formLeadDoctorName = string.Empty;

    [ObservableProperty]
    private string _formDescription = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormIsInactive))]
    private bool _formIsActive = true;

    [ObservableProperty]
    private string _nameError = string.Empty;

    [ObservableProperty]
    private string _feeError = string.Empty;

    public bool FormIsInactive
    {
        get => !FormIsActive;
        set
        {
            if (value)
            {
                FormIsActive = false;
            }
        }
    }

    public bool HasSelection => SelectedSpecialty is not null;
    public bool ShowLinkedStats => !IsCreatingNew && SelectedSpecialty is not null;
    public bool CanDeleteCurrent => !IsCreatingNew && SelectedSpecialty is { CanHardDelete: true };

    public string FormHeaderTitle => IsCreatingNew
        ? "Thêm chuyên khoa mới"
        : SelectedSpecialty is not null
            ? $"Chi tiết chuyên khoa — {SelectedSpecialty.Code}"
            : "Chi tiết chuyên khoa";

    public string FormModeBadge => IsCreatingNew ? "TẠO MỚI" : "CHỈNH SỬA";

    public string DeleteButtonTooltip => IsCreatingNew
        ? "Đang ở chế độ tạo mới"
        : SelectedSpecialty is null
            ? "Chọn một chuyên khoa để xóa"
            : SelectedSpecialty.HasLinkedData
                ? "Không thể xóa cứng vì đã có bác sĩ hoặc lượt khám liên kết (SPC-04). Hãy chọn Ngưng sử dụng."
                : "Xóa vĩnh viễn chuyên khoa chưa phát sinh dữ liệu";

    public string CurrentIntegrityNotice => IsCreatingNew
        ? "Mã chuyên khoa (CKxx) sẽ được cấp tự động khi lưu. Phí khám cố định được áp dụng cho các lượt khám thuộc chuyên khoa này (SPC-02)."
        : SelectedSpecialty?.IntegrityNotice
          ?? "Chọn một chuyên khoa bên trái để xem thông tin chi tiết hoặc chỉnh sửa phí khám.";

    public string CurrentDoctorCountDisplay => SelectedSpecialty is null
        ? "0 bác sĩ"
        : $"{SelectedSpecialty.DoctorCount} bác sĩ";

    public string CurrentVisitCountDisplay => SelectedSpecialty is null
        ? "0 lượt khám"
        : $"{SelectedSpecialty.VisitCount:N0} lượt khám";

    public string FormFeePreview
    {
        get
        {
            if (TryParseMoney(FormFeeText, out var amount) && amount >= 0)
            {
                return string.Format(ViCulture, "Hiển thị: {0:N0} VNĐ / lượt khám", amount);
            }

            return "Nhập số nguyên dương (VD: 150000)";
        }
    }

    public string ResultSummaryText => $"Hiển thị {Specialties.Count} / {Stats.TotalCount} chuyên khoa";
    public bool IsEmpty => !IsLoading && Specialties.Count == 0;

    partial void OnSelectedStatusFilterChanged(CatalogFilterOption<bool?>? value)
    {
        if (!_isInitializingFilters)
        {
            _ = LoadAsync();
        }
    }

    partial void OnSelectedSpecialtyChanged(SpecialtyItem? value)
    {
        if (value is null)
        {
            return;
        }

        IsCreatingNew = false;
        PopulateFormFromItem(value);
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        var previousSelectedId = SelectedSpecialty?.SpecialtyId;
        var keepCreateMode = IsCreatingNew;

        try
        {
            var query = new SpecialtyQuery(
                SearchTerm: SearchTerm,
                IsActiveFilter: SelectedStatusFilter?.Value);

            var items = await _catalogService.GetSpecialtiesAsync(query);
            var stats = await _catalogService.GetSpecialtyStatsAsync();

            Specialties.Clear();
            foreach (var item in items)
            {
                Specialties.Add(item);
            }

            Stats = stats;
            OnPropertyChanged(nameof(ResultSummaryText));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));

            if (!keepCreateMode)
            {
                var nextSelection = previousSelectedId.HasValue
                    ? Specialties.FirstOrDefault(s => s.SpecialtyId == previousSelectedId.Value)
                    : null;

                SelectedSpecialty = nextSelection ?? Specialties.FirstOrDefault();
                if (SelectedSpecialty is null)
                {
                    StartCreateNew();
                }
            }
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
        SelectedStatusFilter = StatusFilters[0];
        _isInitializingFilters = false;
        ClearStatus();
        await LoadAsync();
    }

    [RelayCommand]
    private void StartCreateNew()
    {
        IsCreatingNew = true;
        SelectedSpecialty = null;
        FormCode = "Tự động tạo (CKxx)";
        FormName = string.Empty;
        FormFeeText = "150000";
        FormLeadDoctorName = string.Empty;
        FormDescription = string.Empty;
        FormIsActive = true;
        ClearValidationErrors();
    }

    [RelayCommand]
    private void EditSpecialty(SpecialtyItem? item)
    {
        if (item is null)
        {
            return;
        }

        IsCreatingNew = false;
        SelectedSpecialty = item;
        PopulateFormFromItem(item);
        ClearStatus();
    }

    [RelayCommand]
    private void ResetForm()
    {
        ClearValidationErrors();
        if (IsCreatingNew)
        {
            StartCreateNew();
        }
        else if (SelectedSpecialty is not null)
        {
            PopulateFormFromItem(SelectedSpecialty);
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsLoading)
        {
            return;
        }

        ClearValidationErrors();
        var isValid = true;

        if (string.IsNullOrWhiteSpace(FormName))
        {
            NameError = "Vui lòng nhập tên chuyên khoa.";
            isValid = false;
        }

        if (!TryParseMoney(FormFeeText, out var fee) || fee < 0)
        {
            FeeError = "Phí khám phải là số hợp lệ lớn hơn hoặc bằng 0.";
            isValid = false;
        }

        if (!isValid)
        {
            SetStatus("Vui lòng kiểm tra lại thông tin chuyên khoa trước khi lưu.", isError: true);
            return;
        }

        try
        {
            var request = new SpecialtySaveRequest(
                SpecialtyId: IsCreatingNew ? null : SelectedSpecialty?.SpecialtyId,
                Name: FormName.Trim(),
                ConsultationFee: fee,
                LeadDoctorName: FormLeadDoctorName.Trim(),
                Description: FormDescription.Trim(),
                IsActive: FormIsActive);

            var result = await _catalogService.SaveSpecialtyAsync(request);
            if (!result.Succeeded)
            {
                SetStatus(result.Message, isError: true);
                return;
            }

            IsCreatingNew = false;
            SetStatus(result.Message, isError: false);
            await LoadAsync();

            if (result.Data is not null)
            {
                SelectedSpecialty = Specialties.FirstOrDefault(s => s.SpecialtyId == result.Data.SpecialtyId)
                    ?? Specialties.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(SpecialtyItem? item)
    {
        var target = item ?? SelectedSpecialty;
        if (target is null || IsLoading)
        {
            return;
        }

        var actionVerb = target.IsActive ? "ngưng sử dụng" : "kích hoạt lại";
        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận đổi trạng thái chuyên khoa",
                $"Bạn có chắc chắn muốn {actionVerb} chuyên khoa \"{target.Name}\" ({target.Code})?"))
        {
            return;
        }

        try
        {
            var result = await _catalogService.ToggleSpecialtyStatusAsync(target.SpecialtyId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAsync();
                SelectedSpecialty = Specialties.FirstOrDefault(s => s.SpecialtyId == target.SpecialtyId)
                    ?? Specialties.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDeleteCurrent))]
    private async Task DeleteSelectedAsync()
    {
        if (SelectedSpecialty is null || IsLoading)
        {
            return;
        }

        var target = SelectedSpecialty;
        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận xóa chuyên khoa",
                $"Chuyên khoa \"{target.Name}\" ({target.Code}) chưa có dữ liệu liên kết. Bạn có chắc muốn xóa vĩnh viễn?"))
        {
            return;
        }

        try
        {
            var result = await _catalogService.DeleteSpecialtyAsync(target.SpecialtyId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                SelectedSpecialty = null;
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

        if (Specialties.Count == 0)
        {
            SetStatus("Không có dữ liệu chuyên khoa để xuất.", isError: true);
            return;
        }

        try
        {
            var filePath = _exportCsv(Specialties.ToList());
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                SetStatus($"Đã xuất danh sách chuyên khoa ra tệp: {filePath}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void PopulateFormFromItem(SpecialtyItem item)
    {
        FormCode = item.Code;
        FormName = item.Name;
        FormFeeText = ((long)Math.Round(item.ConsultationFee, 0)).ToString(CultureInfo.InvariantCulture);
        FormLeadDoctorName = item.LeadDoctorName;
        FormDescription = item.Description;
        FormIsActive = item.IsActive;
        ClearValidationErrors();
    }

    private void ClearValidationErrors()
    {
        NameError = string.Empty;
        FeeError = string.Empty;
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
