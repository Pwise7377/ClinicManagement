using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed partial class CalendarDayCellViewModel : ObservableObject
{
    public CalendarDayCellViewModel(
        DateOnly date,
        bool isCurrentMonth,
        bool isToday,
        IReadOnlyList<WorkShiftItem> shifts)
    {
        Date = date;
        IsCurrentMonth = isCurrentMonth;
        IsToday = isToday;
        Shifts = shifts;
    }

    public DateOnly Date { get; }
    public int DayNumber => Date.Day;
    public bool IsCurrentMonth { get; }
    public bool IsToday { get; }
    public IReadOnlyList<WorkShiftItem> Shifts { get; }
    public bool HasShifts => Shifts.Count > 0;
    public bool HasChangeRequest => Shifts.Any(s => s.IsChangeRequested);
    public int TotalAppointments => Shifts.Sum(s => s.BookedAppointmentsCount);
    public string PrimaryShiftSummary => Shifts.Count switch
    {
        0 => string.Empty,
        1 => $"{Shifts[0].StartTime:HH\\:mm}–{Shifts[0].EndTime:HH\\:mm}",
        _ => $"{Shifts.Count} ca trực"
    };
    public string AppointmentBadge => HasShifts ? $"{TotalAppointments} hẹn" : string.Empty;

    [ObservableProperty]
    private bool _isSelected;
}

public sealed partial class DoctorMyShiftsViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly int _doctorId;
    private readonly Func<WorkShiftItem, (WorkShiftItem? Updated, string? Message)> _openChangeRequestDialog;
    private readonly Func<IReadOnlyList<WorkShiftItem>, string, int, int, string?>? _exportCalendar;
    private readonly Action<string>? _openExternalUrl;
    private List<WorkShiftItem> _monthShifts = [];

    public DoctorMyShiftsViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName,
        Func<WorkShiftItem, (WorkShiftItem? Updated, string? Message)> openChangeRequestDialog,
        Func<IReadOnlyList<WorkShiftItem>, string, int, int, string?>? exportCalendar = null,
        Action<string>? openExternalUrl = null)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        _doctorId = doctorId;
        DoctorDisplayName = string.IsNullOrWhiteSpace(doctorDisplayName) ? "Bác sĩ" : doctorDisplayName;
        _openChangeRequestDialog = openChangeRequestDialog ?? throw new ArgumentNullException(nameof(openChangeRequestDialog));
        _exportCalendar = exportCalendar;
        _openExternalUrl = openExternalUrl;

        var today = DateOnly.FromDateTime(DateTime.Today);
        _displayYear = today.Year;
        _displayMonth = today.Month;
        _selectedDate = today;

        CalendarDays = [];
        SelectedDayShifts = [];
    }

    public string DoctorDisplayName { get; }
    public ObservableCollection<CalendarDayCellViewModel> CalendarDays { get; }
    public ObservableCollection<WorkShiftItem> SelectedDayShifts { get; }

    public bool IsMockDataSource => _scheduleService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitleDisplay))]
    private int _displayYear;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitleDisplay))]
    private int _displayMonth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDateTitle))]
    private DateOnly _selectedDate;

    [ObservableProperty]
    private int _totalShiftsThisMonth;

    [ObservableProperty]
    private string _totalHoursDisplay = "0 giờ";

    [ObservableProperty]
    private int _totalAppointmentsThisMonth;

    [ObservableProperty]
    private int _pendingChangeRequestsCount;

    public string MonthTitleDisplay => $"Tháng {DisplayMonth:D2} / {DisplayYear}";

    public string SelectedDateTitle
    {
        get
        {
            var dow = SelectedDate.DayOfWeek switch
            {
                DayOfWeek.Monday => "Thứ Hai",
                DayOfWeek.Tuesday => "Thứ Ba",
                DayOfWeek.Wednesday => "Thứ Tư",
                DayOfWeek.Thursday => "Thứ Năm",
                DayOfWeek.Friday => "Thứ Sáu",
                DayOfWeek.Saturday => "Thứ Bảy",
                _ => "Chủ Nhật"
            };
            return $"{dow}, {SelectedDate:dd/MM/yyyy}";
        }
    }

    public bool IsSelectedDayEmpty => SelectedDayShifts.Count == 0;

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
            var shifts = await _scheduleService.GetDoctorMonthShiftsAsync(_doctorId, DisplayYear, DisplayMonth);
            _monthShifts = shifts.ToList();

            TotalShiftsThisMonth = _monthShifts.Count;
            TotalHoursDisplay = $"{_monthShifts.Sum(s => s.DurationHours):0.#} giờ";
            TotalAppointmentsThisMonth = _monthShifts.Sum(s => s.BookedAppointmentsCount);
            PendingChangeRequestsCount = _monthShifts.Count(s => s.IsChangeRequested);

            BuildCalendarGrid();
            SyncSelectedDayPanel();
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task PreviousMonthAsync()
    {
        var prev = new DateOnly(DisplayYear, DisplayMonth, 1).AddMonths(-1);
        DisplayYear = prev.Year;
        DisplayMonth = prev.Month;
        SelectedDate = prev;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task CurrentMonthAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        DisplayYear = today.Year;
        DisplayMonth = today.Month;
        SelectedDate = today;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task NextMonthAsync()
    {
        var next = new DateOnly(DisplayYear, DisplayMonth, 1).AddMonths(1);
        DisplayYear = next.Year;
        DisplayMonth = next.Month;
        SelectedDate = next;
        await LoadAsync();
    }

    [RelayCommand]
    private void SelectDay(CalendarDayCellViewModel? cell)
    {
        if (cell is null)
        {
            return;
        }

        SelectedDate = cell.Date;
        foreach (var day in CalendarDays)
        {
            day.IsSelected = day.Date == SelectedDate;
        }

        SyncSelectedDayPanel();
    }

    [RelayCommand]
    private async Task RequestChangeAsync(WorkShiftItem? shift)
    {
        var target = shift ?? SelectedDayShifts.FirstOrDefault(s => s.CanRequestChange);
        if (target is null)
        {
            SetStatus("Chọn ngày có ca trực đã duyệt để gửi yêu cầu đổi/hủy ca.", isError: true);
            return;
        }

        var (updated, message) = _openChangeRequestDialog(target);
        if (updated is null)
        {
            return;
        }

        SetStatus(message ?? "Đã gửi yêu cầu đổi/hủy ca tới Admin.", isError: false);
        await LoadAsync();
    }

    [RelayCommand]
    private void ExportCalendar()
    {
        if (_exportCalendar is null)
        {
            SetStatus("Chức năng xuất tệp lịch (.ics) chưa khả dụng trong chế độ xem thử.", isError: true);
            return;
        }

        if (_monthShifts.Count == 0)
        {
            SetStatus("Không có ca làm việc nào trong tháng này để xuất lịch.", isError: true);
            return;
        }

        try
        {
            var file = _exportCalendar(_monthShifts, DoctorDisplayName, DisplayYear, DisplayMonth);
            if (!string.IsNullOrWhiteSpace(file))
            {
                SetStatus($"Đã xuất {_monthShifts.Count} ca trực tháng {DisplayMonth:D2}/{DisplayYear} ra tệp Calendar \"{file}\" — sẵn sàng nhập vào Google Calendar / Outlook.", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể xuất tệp Calendar (.ics): {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void AddShiftToGoogleCalendar(WorkShiftItem? shift)
    {
        if (shift is null)
        {
            return;
        }

        if (_openExternalUrl is null)
        {
            SetStatus("Không thể mở trình duyệt trong môi trường hiện tại.", isError: true);
            return;
        }

        try
        {
            var url = IcsCalendarExportBuilder.BuildGoogleCalendarUrl(shift);
            _openExternalUrl(url);
            SetStatus($"Đã mở Google Calendar để thêm nhanh ca trực {shift.TimeRangeDisplay} ngày {shift.WorkDateDisplay}.", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể mở Google Calendar: {ex.Message}", isError: true);
        }
    }

    private void BuildCalendarGrid()
    {
        CalendarDays.Clear();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var firstOfMonth = new DateOnly(DisplayYear, DisplayMonth, 1);
        var gridStart = InMemoryWorkScheduleService.GetMondayOfWeek(firstOfMonth);

        var shiftMap = _monthShifts
            .GroupBy(s => s.WorkDate)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<WorkShiftItem>)g.OrderBy(x => x.StartTime).ToList());

        for (var i = 0; i < 42; i++)
        {
            var date = gridStart.AddDays(i);
            shiftMap.TryGetValue(date, out var dayShifts);
            var cell = new CalendarDayCellViewModel(
                date,
                isCurrentMonth: date.Month == DisplayMonth && date.Year == DisplayYear,
                isToday: date == today,
                shifts: dayShifts ?? []);
            cell.IsSelected = date == SelectedDate;
            CalendarDays.Add(cell);
        }
    }

    private void SyncSelectedDayPanel()
    {
        SelectedDayShifts.Clear();
        foreach (var s in _monthShifts.Where(x => x.WorkDate == SelectedDate).OrderBy(x => x.StartTime))
        {
            SelectedDayShifts.Add(s);
        }

        OnPropertyChanged(nameof(IsSelectedDayEmpty));
    }

    private void SetStatus(string message, bool isError)
    {
        IsError = isError;
        StatusMessage = message;
    }
}
