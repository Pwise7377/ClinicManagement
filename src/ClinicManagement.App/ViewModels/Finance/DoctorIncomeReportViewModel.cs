using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Finance;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Finance;

public sealed partial class DoctorIncomeReportViewModel : ObservableObject
{
    private readonly IFinanceService _financeService;
    private readonly string _preparedBy;
    private readonly Action<DoctorIncomeReportSnapshot, string>? _openPrintPreview;
    private readonly Func<DoctorIncomeReportSnapshot, string?>? _exportCsv;
    private bool _isInitializing;

    public DoctorIncomeReportViewModel(
        IFinanceService financeService,
        string preparedBy,
        Action<DoctorIncomeReportSnapshot, string>? openPrintPreview = null,
        Func<DoctorIncomeReportSnapshot, string?>? exportCsv = null)
    {
        _financeService = financeService ?? throw new ArgumentNullException(nameof(financeService));
        _preparedBy = preparedBy;
        _openPrintPreview = openPrintPreview;
        _exportCsv = exportCsv;

        var today = DateTime.Today;
        _year = today.Year;
        _month = today.Month;

        SpecialtyFilters = [new("Tất cả chuyên khoa", 0)];
        _isInitializing = true;
        _selectedSpecialtyFilter = SpecialtyFilters[0];
        _isInitializing = false;

        Doctors = [];
    }

    public ObservableCollection<DoctorIncomeItem> Doctors { get; }
    public ObservableCollection<FinanceFilterOption<int>> SpecialtyFilters { get; }

    public bool IsMockDataSource => _financeService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthDisplay))]
    private int _year;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthDisplay))]
    private int _month;

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private FinanceFilterOption<int>? _selectedSpecialtyFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FooterSummaryText))]
    private DoctorIncomeReportSnapshot _snapshot = new(
        DateTime.Today.Year, DateTime.Today.Month, 0, 0, 0m, 0m, 0m, 0m, []);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(BaseSalaryGridLength))]
    [NotifyPropertyChangedFor(nameof(CommissionGridLength))]
    private DoctorIncomeItem? _selectedDoctor;

    public string MonthDisplay => $"Tháng {Month:D2} / {Year}";
    public bool HasSelection => SelectedDoctor is not null;
    public bool IsEmpty => !IsLoading && Doctors.Count == 0;
    public string FooterSummaryText =>
        $"Hiển thị {Snapshot.TotalDoctors} bác sĩ · {Snapshot.TotalPaidInvoices} hóa đơn đã thanh toán · Tổng chi trả: {Snapshot.GrandTotalIncomeDisplay}";

    public System.Windows.GridLength BaseSalaryGridLength =>
        new(Math.Max(5.0, SelectedDoctor?.BaseSalaryRatioPercent ?? 70.0), System.Windows.GridUnitType.Star);

    public System.Windows.GridLength CommissionGridLength =>
        new(Math.Max(5.0, SelectedDoctor?.CommissionRatioPercent ?? 30.0), System.Windows.GridUnitType.Star);

    partial void OnSelectedSpecialtyFilterChanged(FinanceFilterOption<int>? value)
    {
        if (!_isInitializing)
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
            var specialties = await _financeService.GetSpecialtyOptionsAsync();
            SyncSpecialtyFilters(specialties);

            var prevId = SelectedDoctor?.DoctorId;
            var specId = SelectedSpecialtyFilter?.Value is > 0 ? SelectedSpecialtyFilter.Value : (int?)null;
            var snapshot = await _financeService.GetDoctorIncomeReportAsync(Year, Month, specId, SearchTerm);

            Snapshot = snapshot;
            Doctors.Clear();
            foreach (var doc in snapshot.Doctors)
            {
                Doctors.Add(doc);
            }

            SelectedDoctor = prevId.HasValue
                ? Doctors.FirstOrDefault(d => d.DoctorId == prevId.Value) ?? Doctors.FirstOrDefault()
                : Doctors.FirstOrDefault();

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
    private async Task PreviousMonthAsync()
    {
        var prev = new DateOnly(Year, Month, 1).AddMonths(-1);
        Year = prev.Year;
        Month = prev.Month;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task CurrentMonthAsync()
    {
        var today = DateTime.Today;
        Year = today.Year;
        Month = today.Month;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task NextMonthAsync()
    {
        var next = new DateOnly(Year, Month, 1).AddMonths(1);
        Year = next.Year;
        Month = next.Month;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        _isInitializing = true;
        SearchTerm = string.Empty;
        SelectedSpecialtyFilter = SpecialtyFilters[0];
        _isInitializing = false;
        ClearStatus();
        await LoadAsync();
    }

    [RelayCommand]
    private void PrintReport()
    {
        if (_openPrintPreview is null)
        {
            SetStatus("Chức năng xem trước in chưa được kết nối.", isError: true);
            return;
        }

        if (Snapshot.Doctors.Count == 0)
        {
            SetStatus("Không có dữ liệu thu nhập bác sĩ để in.", isError: true);
            return;
        }

        _openPrintPreview(Snapshot, _preparedBy);
    }

    [RelayCommand]
    private void ExportExcel()
    {
        if (_exportCsv is null)
        {
            SetStatus("Chức năng xuất CSV chưa khả dụng trong chế độ xem thử.", isError: true);
            return;
        }

        if (Snapshot.Doctors.Count == 0)
        {
            SetStatus("Không có dữ liệu thu nhập để xuất.", isError: true);
            return;
        }

        try
        {
            var file = _exportCsv(Snapshot);
            if (!string.IsNullOrWhiteSpace(file))
            {
                SetStatus($"Đã xuất báo cáo thu nhập bác sĩ {Snapshot.MonthDisplay} ra tệp: {file}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void SyncSpecialtyFilters(IReadOnlyList<IncomeSpecialtyOption> items)
    {
        var prev = SelectedSpecialtyFilter?.Value ?? 0;
        _isInitializing = true;
        SpecialtyFilters.Clear();
        SpecialtyFilters.Add(new("Tất cả chuyên khoa", 0));
        foreach (var item in items)
        {
            SpecialtyFilters.Add(new(item.Name, item.SpecialtyId));
        }

        SelectedSpecialtyFilter = SpecialtyFilters.FirstOrDefault(x => x.Value == prev) ?? SpecialtyFilters[0];
        _isInitializing = false;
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
