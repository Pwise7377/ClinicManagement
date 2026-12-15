using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed partial class DoctorScheduleViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly Action? _navigateToAppointments;
    private bool _isInitializing;

    public DoctorScheduleViewModel(
        IWorkScheduleService scheduleService,
        Action? navigateToAppointments = null)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        _navigateToAppointments = navigateToAppointments;

        _currentWeekStart = InMemoryWorkScheduleService.GetMondayOfWeek(DateOnly.FromDateTime(DateTime.Today));
        SpecialtyFilters = [new("Tất cả chuyên khoa", 0)];
        _isInitializing = true;
        _selectedSpecialtyFilter = SpecialtyFilters[0];
        _isInitializing = false;

        Rows = [];
    }

    public ObservableCollection<WeeklyDoctorScheduleRow> Rows { get; }
    public ObservableCollection<ScheduleFilterOption<int>> SpecialtyFilters { get; }

    public bool IsMockDataSource => _scheduleService.IsMockDataSource;
    public bool CanNavigateAppointments => _navigateToAppointments is not null;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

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
    private string _footerSummaryText = string.Empty;

    [ObservableProperty]
    private string _selectedShiftHint = "Nhấp vào ca bất kỳ để xem khung giờ trống hoặc bấm Đặt lịch hẹn.";

    public bool IsEmpty => !IsLoading && Rows.Count == 0;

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
            var matrix = await _scheduleService.GetWeeklyMatrixAsync(
                CurrentWeekStart,
                specId,
                SearchTerm,
                approvedOnly: true);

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

            FooterSummaryText = $"Tuần {matrix.WeekRangeDisplay} · {matrix.Rows.Count} bác sĩ · {matrix.TotalApprovedShifts} ca đã duyệt · {matrix.TotalFreeSlots} slot khám còn trống";
            StatusMessage = string.Empty;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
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
        await LoadAsync();
    }

    [RelayCommand]
    private void InspectShift(WorkShiftItem? shift)
    {
        if (shift is null)
        {
            return;
        }

        SelectedShiftHint = $"{shift.DoctorName} ({shift.SpecialtyName}) · {shift.FullDateDisplay} · {shift.TimeRangeDisplay} · {shift.SlotAvailabilityDisplay}";
    }

    [RelayCommand]
    private void OpenAppointments()
    {
        _navigateToAppointments?.Invoke();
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
}
