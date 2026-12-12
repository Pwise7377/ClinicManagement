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
    private readonly Action<IReadOnlyList<PatientListItem>, string>? _printPatientList;
    private readonly Func<IReadOnlyList<PatientListItem>, string?>? _exportPatientCsv;
    private readonly Action<PatientListItem>? _bookAppointmentForPatient;

    private PatientLookups _lookups = new([], []);
    private bool _lookupsLoaded;
    private bool _isRevertingSelection;

    public PatientsViewModel(
        IPatientService patientService,
        IInsuranceLookupService insuranceLookupService,
        bool canManagePatients,
        bool canEditTier,
        bool canViewClinicalDetails,
        string currentUserDisplayName,
        Func<PatientListItem?, PatientLookups, string?> openPatientForm,
        Func<string, string, bool> confirmAction,
        Action<IReadOnlyList<PatientListItem>, string>? printPatientList = null,
        Func<IReadOnlyList<PatientListItem>, string?>? exportPatientCsv = null,
        Action<PatientListItem>? bookAppointmentForPatient = null,
        Func<int, Task>? openClinicalVisitAsync = null)
    {
        _patientService = patientService ?? throw new ArgumentNullException(nameof(patientService));
        ArgumentNullException.ThrowIfNull(insuranceLookupService);

        CanManagePatients = canManagePatients;
        CanBookAppointment = bookAppointmentForPatient is not null;
        _openPatientForm = openPatientForm ?? throw new ArgumentNullException(nameof(openPatientForm));
        _confirmAction = confirmAction ?? throw new ArgumentNullException(nameof(confirmAction));
        _printPatientList = printPatientList;
        _exportPatientCsv = exportPatientCsv;
        _bookAppointmentForPatient = bookAppointmentForPatient;

        Detail = new PatientDetailViewModel(
            _patientService,
            insuranceLookupService,
            canManagePatients,
            canEditTier,
            canViewClinicalDetails,
            currentUserDisplayName,
            HandleDetailSavedAsync,
            openClinicalVisitAsync);

        TierFilterOptions =
        [
            new TierFilterOption(null, "Tất cả hạng")
        ];
        _selectedTierFilter = TierFilterOptions[0];

        GenderFilterOptions =
        [
            new GenderFilterOption(null, "Tất cả GT"),
            new GenderFilterOption("Nam", "Nam"),
            new GenderFilterOption("Nữ", "Nữ"),
            new GenderFilterOption("Khác", "Khác")
        ];
        _selectedGenderFilter = GenderFilterOptions[0];

        TypeFilterOptions =
        [
            new PatientTypeFilterOption(null, "Tất cả loại"),
            new PatientTypeFilterOption(false, "BN mới"),
            new PatientTypeFilterOption(true, "BN cũ")
        ];
        _selectedTypeFilter = TypeFilterOptions[0];

        BirthYearFilterOptions =
        [
            new BirthYearFilterOption(null, null, "Mọi năm sinh"),
            new BirthYearFilterOption(null, 1979, "Trước 1980"),
            new BirthYearFilterOption(1980, 1995, "1980 – 1995"),
            new BirthYearFilterOption(1996, null, "Từ 1996")
        ];
        _selectedBirthYearFilter = BirthYearFilterOptions[0];
    }

    public bool CanManagePatients { get; }
    public bool CanBookAppointment { get; }
    public bool IsMockDataSource => _patientService.IsMockDataSource;
    public PatientDetailViewModel Detail { get; }

    public ObservableCollection<PatientRowViewModel> Patients { get; } = [];
    public ObservableCollection<TierFilterOption> TierFilterOptions { get; }
    public IReadOnlyList<GenderFilterOption> GenderFilterOptions { get; }
    public IReadOnlyList<PatientTypeFilterOption> TypeFilterOptions { get; }
    public IReadOnlyList<BirthYearFilterOption> BirthYearFilterOptions { get; }

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private TierFilterOption? _selectedTierFilter;

    [ObservableProperty]
    private GenderFilterOption? _selectedGenderFilter;

    [ObservableProperty]
    private PatientTypeFilterOption? _selectedTypeFilter;

    [ObservableProperty]
    private BirthYearFilterOption? _selectedBirthYearFilter;

    [ObservableProperty]
    private bool _onlyFollowUpDue;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeletePatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(BookAppointmentCommand))]
    private PatientRowViewModel? _selectedPatient;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageRangeSummary))]
    [NotifyPropertyChangedFor(nameof(PageNumberDisplay))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private int _currentPage = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageRangeSummary))]
    [NotifyPropertyChangedFor(nameof(PageNumberDisplay))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private int _totalPages = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageRangeSummary))]
    [NotifyPropertyChangedFor(nameof(ListCounterBadge))]
    [NotifyPropertyChangedFor(nameof(HasPatients))]
    private int _totalCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListCounterBadge))]
    private int _totalActivePatients;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowUpChipLabel))]
    private int _followUpDueCount;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearFiltersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleFollowUpDueCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddPatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeletePatientCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintListCommand))]
    [NotifyCanExecuteChangedFor(nameof(BookAppointmentCommand))]
    private bool _isBusy;

    public bool HasPatients => TotalCount > 0;
    public string ListCounterBadge => $"{TotalCount} / {TotalActivePatients} BN";
    public string FollowUpChipLabel => $"Đến hạn tái khám ({FollowUpDueCount})";
    public string PageNumberDisplay => $"Trang {CurrentPage} / {TotalPages}";

    public string PageRangeSummary
    {
        get
        {
            if (TotalCount == 0 || Patients.Count == 0)
            {
                return "Không có hồ sơ phù hợp";
            }

            var start = ((CurrentPage - 1) * DefaultPageSize) + 1;
            var end = start + Patients.Count - 1;
            return $"Hiển thị {start}–{end} / {TotalCount} hồ sơ";
        }
    }

    partial void OnSelectedPatientChanged(PatientRowViewModel? oldValue, PatientRowViewModel? newValue)
    {
        if (_isRevertingSelection)
        {
            return;
        }

        if (oldValue is not null &&
            !ReferenceEquals(oldValue, newValue) &&
            Detail.HasUnsavedChanges)
        {
            var discard = _confirmAction(
                "Thay đổi chưa được lưu",
                $"Hồ sơ \"{oldValue.FullName}\" ({oldValue.PatientCode}) đang có chỉnh sửa chưa lưu. Bạn có muốn bỏ thay đổi và chuyển sang hồ sơ khác?");

            if (!discard)
            {
                var syncContext = SynchronizationContext.Current;
                void RevertSelection()
                {
                    _isRevertingSelection = true;
                    try
                    {
                        SelectedPatient = oldValue;
                    }
                    finally
                    {
                        _isRevertingSelection = false;
                    }
                }

                if (syncContext is not null)
                {
                    syncContext.Post(_ => RevertSelection(), null);
                }
                else
                {
                    RevertSelection();
                }

                return;
            }
        }

        Detail.LoadPatient(newValue?.Model);
    }

    partial void OnSelectedTierFilterChanged(TierFilterOption? value) => TriggerAutoSearch();
    partial void OnSelectedGenderFilterChanged(GenderFilterOption? value) => TriggerAutoSearch();
    partial void OnSelectedTypeFilterChanged(PatientTypeFilterOption? value) => TriggerAutoSearch();
    partial void OnSelectedBirthYearFilterChanged(BirthYearFilterOption? value) => TriggerAutoSearch();

    private void TriggerAutoSearch()
    {
        if (_lookupsLoaded && SearchCommand.CanExecute(null))
        {
            _ = SearchCommand.ExecuteAsync(null);
        }
    }

    private bool CanRunQuery() => !IsBusy;
    private bool CanModify() => !IsBusy && CanManagePatients;
    private bool CanDeleteSelected() => !IsBusy && CanManagePatients && SelectedPatient is not null;
    private bool CanBookSelected() => !IsBusy && CanBookAppointment && SelectedPatient is not null;
    private bool CanGoPrevious() => !IsBusy && CurrentPage > 1;
    private bool CanGoNext() => !IsBusy && CurrentPage < TotalPages;

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task LoadAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadPageAsync(CurrentPage, preferredPatientId: SelectedPatient?.PatientId, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task SearchAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadPageAsync(1, preferredPatientId: SelectedPatient?.PatientId, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task ToggleFollowUpDueAsync()
    {
        OnlyFollowUpDue = !OnlyFollowUpDue;
        await LoadPageAsync(1, preferredPatientId: SelectedPatient?.PatientId, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task ClearFiltersAsync()
    {
        _lookupsLoaded = false;
        SearchText = string.Empty;
        SelectedTierFilter = TierFilterOptions.FirstOrDefault();
        SelectedGenderFilter = GenderFilterOptions[0];
        SelectedTypeFilter = TypeFilterOptions[0];
        SelectedBirthYearFilter = BirthYearFilterOptions[0];
        OnlyFollowUpDue = false;
        _lookupsLoaded = true;

        await LoadPageAsync(1, preferredPatientId: SelectedPatient?.PatientId, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private async Task PreviousPageAsync() =>
        await LoadPageAsync(CurrentPage - 1, preferredPatientId: null, clearStatus: false);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextPageAsync() =>
        await LoadPageAsync(CurrentPage + 1, preferredPatientId: null, clearStatus: false);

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
        await LoadPageAsync(1, preferredPatientId: null, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelected))]
    private async Task DeletePatientAsync(PatientRowViewModel? row)
    {
        var target = row ?? SelectedPatient;
        if (target is null)
        {
            return;
        }

        var confirmed = _confirmAction(
            "Xác nhận ẩn hồ sơ bệnh nhân",
            $"Bạn có chắc chắn muốn ẩn hồ sơ bệnh nhân \"{target.FullName}\" ({target.PatientCode})? Dữ liệu khám cũ vẫn được lưu trữ theo quy định (BR-11).");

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

        await LoadPageAsync(CurrentPage, preferredPatientId: null, clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanBookSelected))]
    private void BookAppointment()
    {
        if (SelectedPatient is null || _bookAppointmentForPatient is null)
        {
            return;
        }

        _bookAppointmentForPatient(SelectedPatient.Model);
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task ExportCsvAsync()
    {
        if (_exportPatientCsv is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var items = await _patientService.ExportAsync(BuildQuery(pageNumber: 1));
            var message = _exportPatientCsv(items);
            if (!string.IsNullOrWhiteSpace(message))
            {
                IsError = false;
                StatusMessage = message;
            }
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
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task PrintListAsync()
    {
        if (_printPatientList is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var items = await _patientService.ExportAsync(BuildQuery(pageNumber: 1));
            _printPatientList(items, BuildFilterSummary());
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
    }

    private async Task HandleDetailSavedAsync(int savedPatientId, string successMessage)
    {
        IsError = false;
        StatusMessage = successMessage;
        await LoadPageAsync(CurrentPage, preferredPatientId: savedPatientId, clearStatus: false);
    }

    private PatientQuery BuildQuery(int pageNumber) => new(
        SearchTerm: SearchText,
        TierId: SelectedTierFilter?.TierId,
        IsReturning: SelectedTypeFilter?.IsReturning,
        PageNumber: pageNumber,
        PageSize: DefaultPageSize,
        Gender: SelectedGenderFilter?.Gender,
        BirthYearFrom: SelectedBirthYearFilter?.YearFrom,
        BirthYearTo: SelectedBirthYearFilter?.YearTo,
        OnlyFollowUpDue: OnlyFollowUpDue);

    private string BuildFilterSummary()
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            parts.Add($"Từ khóa: \"{SearchText.Trim()}\"");
        }
        if (SelectedTierFilter?.TierId is not null)
        {
            parts.Add(SelectedTierFilter.DisplayName);
        }
        if (SelectedGenderFilter?.Gender is not null)
        {
            parts.Add(SelectedGenderFilter.DisplayName);
        }
        if (SelectedTypeFilter?.IsReturning is not null)
        {
            parts.Add(SelectedTypeFilter.DisplayName);
        }
        if (SelectedBirthYearFilter?.YearFrom is not null || SelectedBirthYearFilter?.YearTo is not null)
        {
            parts.Add($"Năm sinh: {SelectedBirthYearFilter.DisplayName}");
        }
        if (OnlyFollowUpDue)
        {
            parts.Add("Đến hạn tái khám");
        }

        return parts.Count == 0 ? "Tất cả hồ sơ đang hoạt động" : string.Join(" • ", parts);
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
            Detail.UpdateLookups(_lookups);

            var selectedId = SelectedTierFilter?.TierId;
            TierFilterOptions.Clear();
            TierFilterOptions.Add(new TierFilterOption(null, "Tất cả hạng"));
            foreach (var tier in _lookups.Tiers)
            {
                TierFilterOptions.Add(new TierFilterOption(tier.TierId, $"Hạng {tier.Name}"));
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

    private async Task LoadPageAsync(int pageNumber, int? preferredPatientId, bool clearStatus)
    {
        IsBusy = true;
        if (clearStatus)
        {
            StatusMessage = string.Empty;
            IsError = false;
        }

        try
        {
            var stats = await _patientService.GetOverviewStatsAsync();
            TotalActivePatients = stats.TotalActivePatients;
            FollowUpDueCount = stats.FollowUpDueCount;

            var paged = await _patientService.SearchAsync(BuildQuery(pageNumber));

            _isRevertingSelection = true;
            try
            {
                Patients.Clear();
                foreach (var item in paged.Items)
                {
                    Patients.Add(new PatientRowViewModel(item));
                }

                CurrentPage = paged.PageNumber;
                TotalPages = paged.TotalPages;
                TotalCount = paged.TotalCount;

                var targetRow = preferredPatientId.HasValue
                    ? Patients.FirstOrDefault(p => p.PatientId == preferredPatientId.Value)
                    : null;
                targetRow ??= Patients.FirstOrDefault();

                SelectedPatient = targetRow;
            }
            finally
            {
                _isRevertingSelection = false;
            }

            Detail.LoadPatient(SelectedPatient?.Model);
            OnPropertyChanged(nameof(PageRangeSummary));
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
            Patients.Clear();
            CurrentPage = 1;
            TotalPages = 1;
            TotalCount = 0;
            SelectedPatient = null;
            Detail.LoadPatient(null);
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
