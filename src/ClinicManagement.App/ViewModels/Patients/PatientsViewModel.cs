using System.Collections.ObjectModel;
using System.Data.Common;
using ClinicManagement.App.Services.Patients;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Patients;

public partial class PatientsViewModel : ObservableObject
{
    private const int DefaultPageSize = 8;

    private readonly IPatientService _patientService;
    private readonly Func<PatientListItem?, PatientLookups, string?> _openPatientForm;
    private readonly Func<string, string, bool> _confirmAction;
    private PatientLookups _lookups = new([], []);
    private bool _lookupsLoaded;

    public PatientsViewModel(
        IPatientService patientService,
        bool canManagePatients,
        Func<PatientListItem?, PatientLookups, string?> openPatientForm,
        Func<string, string, bool> confirmAction)
    {
        _patientService = patientService ?? throw new ArgumentNullException(nameof(patientService));
        CanManagePatients = canManagePatients;
        _openPatientForm = openPatientForm ?? throw new ArgumentNullException(nameof(openPatientForm));
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));

        TierFilterOptions =
        [
            new TierFilterOption(null, "Tất cả hạng")
        ];
        _selectedTierFilter = TierFilterOptions[0];

        TypeFilterOptions =
        [
            new PatientTypeFilterOption(null, "Tất cả phân loại"),
            new PatientTypeFilterOption(false, "Bệnh nhân mới"),
            new PatientTypeFilterOption(true, "Bệnh nhân cũ")
        ];
        _selectedTypeFilter = TypeFilterOptions[0];
    }

    public bool CanManagePatients { get; }
    public bool IsMockDataSource => _patientService.IsMockDataSource;
    public ObservableCollection<PatientRowViewModel> Patients { get; } = [];
    public ObservableCollection<TierFilterOption> TierFilterOptions { get; }
    public IReadOnlyList<PatientTypeFilterOption> TypeFilterOptions { get; }

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private TierFilterOption? _selectedTierFilter;

    [ObservableProperty]
    private PatientTypeFilterOption? _selectedTypeFilter;

    [ObservableProperty]
    private PatientRowViewModel? _selectedPatient;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageSummary))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private int _currentPage = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageSummary))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private int _totalPages = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageSummary))]
    private int _totalCount;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearFiltersCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddPatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(EditPatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeletePatientCommand))]
    private bool _isBusy;

    public string PageSummary => $"Trang {CurrentPage} / {TotalPages} • Tổng {TotalCount} bệnh nhân";

    partial void OnSelectedTierFilterChanged(TierFilterOption? value)
    {
        if (_lookupsLoaded && SearchCommand.CanExecute(null))
        {
            _ = SearchCommand.ExecuteAsync(null);
        }
    }

    partial void OnSelectedTypeFilterChanged(PatientTypeFilterOption? value)
    {
        if (_lookupsLoaded && SearchCommand.CanExecute(null))
        {
            _ = SearchCommand.ExecuteAsync(null);
        }
    }

    private bool CanRunQuery() => !IsBusy;
    private bool CanModify() => !IsBusy && CanManagePatients;
    private bool CanGoPrevious() => !IsBusy && CurrentPage > 1;
    private bool CanGoNext() => !IsBusy && CurrentPage < TotalPages;

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task LoadAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadPageAsync(CurrentPage, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task SearchAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadPageAsync(1, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task ClearFiltersAsync()
    {
        SearchText = string.Empty;
        SelectedTierFilter = TierFilterOptions.FirstOrDefault();
        SelectedTypeFilter = TypeFilterOptions[0];
        await LoadPageAsync(1, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private async Task PreviousPageAsync() => await LoadPageAsync(CurrentPage - 1, clearStatus: false);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextPageAsync() => await LoadPageAsync(CurrentPage + 1, clearStatus: false);

    [RelayCommand(CanExecute = nameof(CanModify))]
    private async Task AddPatientAsync()
    {
        await EnsureLookupsLoadedAsync();
        var message = _openPatientForm(null, _lookups);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await LoadPageAsync(1, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanModify))]
    private async Task EditPatientAsync(PatientRowViewModel? row)
    {
        var target = row ?? SelectedPatient;
        if (target is null)
        {
            return;
        }

        await EnsureLookupsLoadedAsync();
        var latest = await _patientService.GetByIdAsync(target.PatientId) ?? target.Model;
        var message = _openPatientForm(latest, _lookups);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await LoadPageAsync(CurrentPage, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanModify))]
    private async Task DeletePatientAsync(PatientRowViewModel? row)
    {
        var target = row ?? SelectedPatient;
        if (target is null)
        {
            return;
        }

        var confirmed = _confirmAction(
            "Xác nhận ẩn hồ sơ bệnh nhân",
            $"Bạn có chắc chắn muốn ẩn hồ sơ bệnh nhân \"{target.FullName}\" ({target.PatientCode})? Dữ liệu khám cũ vẫn được lưu trữ.");

        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _patientService.SoftDeleteAsync(target.PatientId);
            IsError = !result.Succeeded;
            StatusMessage = result.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        await LoadPageAsync(CurrentPage, clearStatus: false);
    }

    private async Task EnsureLookupsLoadedAsync()
    {
        if (_lookupsLoaded)
        {
            return;
        }

        try
        {
            _lookups = await _patientService.GetLookupsAsync();
            var selectedId = SelectedTierFilter?.TierId;

            TierFilterOptions.Clear();
            TierFilterOptions.Add(new TierFilterOption(null, "Tất cả hạng"));
            foreach (var tier in _lookups.Tiers)
            {
                TierFilterOptions.Add(new TierFilterOption(tier.TierId, tier.Name));
            }

            SelectedTierFilter = TierFilterOptions.FirstOrDefault(t => t.TierId == selectedId) ?? TierFilterOptions[0];
            _lookupsLoaded = true;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải danh mục hạng bệnh nhân và BHYT.";
        }
    }

    private async Task LoadPageAsync(int pageNumber, bool clearStatus)
    {
        IsBusy = true;
        if (clearStatus)
        {
            StatusMessage = string.Empty;
            IsError = false;
        }

        try
        {
            var query = new PatientQuery(
                SearchText,
                SelectedTierFilter?.TierId,
                SelectedTypeFilter?.IsReturning,
                pageNumber,
                DefaultPageSize);

            var paged = await _patientService.SearchAsync(query);

            Patients.Clear();
            foreach (var item in paged.Items)
            {
                Patients.Add(new PatientRowViewModel(item));
            }

            CurrentPage = paged.PageNumber;
            TotalPages = paged.TotalPages;
            TotalCount = paged.TotalCount;
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
            Patients.Clear();
            CurrentPage = 1;
            TotalPages = 1;
            TotalCount = 0;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải danh sách bệnh nhân. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
