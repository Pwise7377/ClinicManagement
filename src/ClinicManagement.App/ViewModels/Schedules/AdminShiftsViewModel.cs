using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed partial class AdminShiftsViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly string _approverName;
    private readonly Func<DateOnly, (WorkShiftItem? Created, string? Message)> _openAssignDialog;
    private readonly Func<string, string, bool>? _confirmAction;
    private readonly Func<WeeklyScheduleMatrix, string?>? _exportCsv;
    private bool _isInitializing;
    private WeeklyScheduleMatrix? _latestMatrix;

    public AdminShiftsViewModel(
        IWorkScheduleService scheduleService,
        string approverName,
        Func<DateOnly, (WorkShiftItem? Created, string? Message)> openAssignDialog,
        Func<string, string, bool>? confirmAction = null,
        Func<WeeklyScheduleMatrix, string?>? exportCsv = null)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        _approverName = approverName;
        _openAssignDialog = openAssignDialog ?? throw new ArgumentNullException(nameof(openAssignDialog));
        _confirmAction = confirmAction;
        _exportCsv = exportCsv;

        _currentWeekStart = InMemoryWorkScheduleService.GetMondayOfWeek(DateOnly.FromDateTime(DateTime.Today));
        SpecialtyFilters = [new("Tất cả chuyên khoa", 0)];
        _isInitializing = true;
        _selectedSpecialtyFilter = SpecialtyFilters[0];
        _isInitializing = false;

        Rows = [];
        PendingAvailabilities = [];
        ChangeRequests = [];
    }

    public ObservableCollection<WeeklyDoctorScheduleRow> Rows { get; }
    public ObservableCollection<DoctorAvailabilityItem> PendingAvailabilities { get; }
    public ObservableCollection<WorkShiftItem> ChangeRequests { get; }
    public ObservableCollection<ScheduleFilterOption<int>> SpecialtyFilters { get; }

    public bool IsMockDataSource => _scheduleService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private DateOnly _currentWeekStart;

    [ObservableProperty]
    private string _weekRangeDisplay = string.Empty;

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private ScheduleFilterOption<int>? _selectedSpecialtyFilter;

    [ObservableProperty]
    private string _monHeader = "T2";
    [ObservableProperty]
    private string _tueHeader = "T3";
    [ObservableProperty]
    private string _wedHeader = "T4";
    [ObservableProperty]
    private string _thuHeader = "T5";
    [ObservableProperty]
    private string _friHeader = "T6";
    [ObservableProperty]
    private string _satHeader = "T7";
    [ObservableProperty]
    private string _sunHeader = "CN";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingApprovals))]
    [NotifyPropertyChangedFor(nameof(PendingBadgeText))]
    private int _pendingApprovalCount;

    [ObservableProperty]
    private string _matrixFooterText = string.Empty;

    public bool HasPendingApprovals => PendingApprovalCount > 0;
    public string PendingBadgeText => $"{PendingApprovalCount} chờ duyệt";
    public bool IsMatrixEmpty => !IsLoading && Rows.Count == 0;
    public bool IsPendingAvailabilitiesEmpty => !IsLoading && PendingAvailabilities.Count == 0;
    public bool IsChangeRequestsEmpty => !IsLoading && ChangeRequests.Count == 0;

    partial void OnSelectedSpecialtyFilterChanged(ScheduleFilterOption<int>? value)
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
            var specialties = await _scheduleService.GetSpecialtyOptionsAsync();
            SyncSpecialtyFilters(specialties);

            var specId = SelectedSpecialtyFilter?.Value is > 0 ? SelectedSpecialtyFilter.Value : (int?)null;
            var matrix = await _scheduleService.GetWeeklyMatrixAsync(CurrentWeekStart, specId, SearchTerm, approvedOnly: false);
            _latestMatrix = matrix;

            WeekRangeDisplay = matrix.WeekRangeDisplay;
            MonHeader = FormatHeader(matrix.Headers[0]);
            TueHeader = FormatHeader(matrix.Headers[1]);
            WedHeader = FormatHeader(matrix.Headers[2]);
            ThuHeader = FormatHeader(matrix.Headers[3]);
            FriHeader = FormatHeader(matrix.Headers[4]);
            SatHeader = FormatHeader(matrix.Headers[5]);
            SunHeader = FormatHeader(matrix.Headers[6]);

            Rows.Clear();
            foreach (var row in matrix.Rows)
            {
                Rows.Add(row);
            }

            MatrixFooterText = $"Tuần {matrix.WeekRangeDisplay} · {matrix.Rows.Count} bác sĩ · {matrix.TotalApprovedShifts} ca đã duyệt · {matrix.TotalFreeSlots} slot khám còn trống";

            var pendingAvails = await _scheduleService.GetAvailabilitiesAsync(
                doctorId: null,
                specialtyId: specId,
                statusFilter: AvailabilityStatuses.Pending);

            PendingAvailabilities.Clear();
            foreach (var item in pendingAvails)
            {
                PendingAvailabilities.Add(item);
            }

            var changeReqs = await _scheduleService.GetChangeRequestedShiftsAsync();
            ChangeRequests.Clear();
            foreach (var req in changeReqs)
            {
                ChangeRequests.Add(req);
            }

            PendingApprovalCount = matrix.PendingApprovalCount;
            OnPropertyChanged(nameof(IsMatrixEmpty));
            OnPropertyChanged(nameof(IsPendingAvailabilitiesEmpty));
            OnPropertyChanged(nameof(IsChangeRequestsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsMatrixEmpty));
            OnPropertyChanged(nameof(IsPendingAvailabilitiesEmpty));
            OnPropertyChanged(nameof(IsChangeRequestsEmpty));
        }
    }

    [RelayCommand]
    private async Task PreviousWeekAsync()
    {
        CurrentWeekStart = CurrentWeekStart.AddDays(-7);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ThisWeekAsync()
    {
        CurrentWeekStart = InMemoryWorkScheduleService.GetMondayOfWeek(DateOnly.FromDateTime(DateTime.Today));
        await LoadAsync();
    }

    [RelayCommand]
    private async Task NextWeekAsync()
    {
        CurrentWeekStart = CurrentWeekStart.AddDays(7);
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
    private void JumpToApprovalTab()
    {
        SelectedTabIndex = 1;
    }

    [RelayCommand]
    private async Task AssignNewShiftAsync()
    {
        var defaultDate = DateOnly.FromDateTime(DateTime.Today);
        if (defaultDate < CurrentWeekStart || defaultDate > CurrentWeekStart.AddDays(6))
        {
            defaultDate = CurrentWeekStart;
        }

        var (created, message) = _openAssignDialog(defaultDate);
        if (created is null)
        {
            return;
        }

        SetStatus(message ?? "Đã xếp ca làm việc mới.", isError: false);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ApproveAvailabilityAsync(DoctorAvailabilityItem? item)
    {
        if (item is null || IsLoading)
        {
            return;
        }

        try
        {
            var result = await _scheduleService.ApproveAvailabilityAsync(item.AvailabilityId, _approverName);
            SetStatus(result.Message, isError: !result.Succeeded);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task RejectAvailabilityAsync(DoctorAvailabilityItem? item)
    {
        if (item is null || IsLoading)
        {
            return;
        }

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận từ chối đăng ký",
                $"Từ chối đăng ký lịch rảnh của {item.DoctorName} ngày {item.WorkDateDisplay} ({item.TimeRangeDisplay})?"))
        {
            return;
        }

        try
        {
            var result = await _scheduleService.RejectAvailabilityAsync(item.AvailabilityId, "Phòng khám đã đủ nhân sự khung giờ này");
            SetStatus(result.Message, isError: !result.Succeeded);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task ApproveShiftCancelAsync(WorkShiftItem? item)
    {
        if (item is null || IsLoading)
        {
            return;
        }

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận duyệt hủy ca",
                $"Duyệt hủy ca của {item.DoctorName} ngày {item.WorkDateDisplay} ({item.TimeRangeDisplay})?"))
        {
            return;
        }

        try
        {
            var result = await _scheduleService.ApproveShiftCancelAsync(item.ShiftId);
            SetStatus(result.Message, isError: !result.Succeeded);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task RejectShiftChangeAsync(WorkShiftItem? item)
    {
        if (item is null || IsLoading)
        {
            return;
        }

        try
        {
            var result = await _scheduleService.RejectShiftChangeAsync(item.ShiftId);
            SetStatus(result.Message, isError: !result.Succeeded);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task DeleteShiftAsync(WorkShiftItem? item)
    {
        if (item is null || IsLoading)
        {
            return;
        }

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận xóa ca làm việc",
                $"Bạn muốn xóa ca {item.TimeRangeDisplay} ngày {item.WorkDateDisplay} của {item.DoctorName}?"))
        {
            return;
        }

        try
        {
            var result = await _scheduleService.DeleteShiftAsync(item.ShiftId);
            SetStatus(result.Message, isError: !result.Succeeded);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private void ExportExcel()
    {
        if (_exportCsv is null || _latestMatrix is null)
        {
            SetStatus("Chức năng xuất CSV chưa khả dụng.", isError: true);
            return;
        }

        try
        {
            var file = _exportCsv(_latestMatrix);
            if (!string.IsNullOrWhiteSpace(file))
            {
                SetStatus($"Đã xuất lịch ca làm việc tuần ra tệp: {file}", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp CSV: {ex.Message}", isError: true);
        }
    }

    private void SyncSpecialtyFilters(IReadOnlyList<ScheduleSpecialtyOption> items)
    {
        var prev = SelectedSpecialtyFilter?.Value ?? 0;
        _isInitializing = true;
        SpecialtyFilters.Clear();
        SpecialtyFilters.Add(new("Tất cả chuyên khoa", 0));
        foreach (var s in items)
        {
            SpecialtyFilters.Add(new(s.Name, s.SpecialtyId));
        }

        SelectedSpecialtyFilter = SpecialtyFilters.FirstOrDefault(x => x.Value == prev) ?? SpecialtyFilters[0];
        _isInitializing = false;
    }

    private static string FormatHeader(WeekDayHeaderInfo h) =>
        h.IsToday ? $"{h.DayName} ({h.ShortDate}) •" : $"{h.DayName} ({h.ShortDate})";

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
