using System.Collections.ObjectModel;
using System.Data.Common;
using ClinicManagement.App.Services.Appointments;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Appointments;

public partial class AppointmentsViewModel : ObservableObject
{
    private static readonly (TimeOnly Start, TimeOnly End, string DurationLabel)[] MorningSlots =
    [
        (new TimeOnly(7, 30), new TimeOnly(8, 30), "60 phút"),
        (new TimeOnly(8, 30), new TimeOnly(9, 30), "60 phút"),
        (new TimeOnly(9, 30), new TimeOnly(10, 30), "60 phút"),
        (new TimeOnly(10, 30), new TimeOnly(11, 30), "60 phút")
    ];

    private static readonly (TimeOnly Start, TimeOnly End, string DurationLabel)[] AfternoonSlots =
    [
        (new TimeOnly(13, 30), new TimeOnly(14, 30), "60 phút"),
        (new TimeOnly(14, 30), new TimeOnly(15, 30), "60 phút"),
        (new TimeOnly(15, 30), new TimeOnly(17, 0), "90 phút")
    ];

    private readonly IAppointmentService _appointmentService;
    private readonly Func<AppointmentLookups, DateTime?, int?, string?> _openCreateDialog;
    private readonly Func<AppointmentListItem, AppointmentLookups, DateTime?, string?> _openRescheduleDialog;
    private readonly Func<AppointmentListItem, string?> _openCancelDialog;
    private AppointmentLookups _lookups = new([], []);
    private bool _lookupsLoaded;
    private bool _suppressReload;

    public AppointmentsViewModel(
        IAppointmentService appointmentService,
        bool canManageAppointments,
        Func<AppointmentLookups, DateTime?, int?, string?> openCreateDialog,
        Func<AppointmentListItem, AppointmentLookups, DateTime?, string?> openRescheduleDialog,
        Func<AppointmentListItem, string?> openCancelDialog)
    {
        _appointmentService = appointmentService ?? throw new ArgumentNullException(nameof(appointmentService));
        CanManageAppointments = canManageAppointments;
        _openCreateDialog = openCreateDialog ?? throw new ArgumentNullException(nameof(openCreateDialog));
        _openRescheduleDialog = openRescheduleDialog ?? throw new ArgumentNullException(nameof(openRescheduleDialog));
        _openCancelDialog = openCancelDialog ?? throw new ArgumentNullException(nameof(openCancelDialog));

        SpecialtyFilterOptions = [new SpecialtyFilterOption(null, "Tất cả chuyên khoa")];
        _selectedSpecialtyFilter = SpecialtyFilterOptions[0];

        DoctorFilterOptions = [new DoctorFilterOption(null, "Tất cả bác sĩ")];
        _selectedDoctorFilter = DoctorFilterOptions[0];

        StatusFilterOptions =
        [
            new StatusFilterOption(null, "Tất cả trạng thái"),
            new StatusFilterOption(AppointmentStatuses.Scheduled, AppointmentStatuses.Scheduled),
            new StatusFilterOption(AppointmentStatuses.CheckedIn, AppointmentStatuses.CheckedIn),
            new StatusFilterOption(AppointmentStatuses.Examined, AppointmentStatuses.Examined),
            new StatusFilterOption(AppointmentStatuses.Cancelled, AppointmentStatuses.Cancelled),
            new StatusFilterOption(AppointmentStatuses.NoShow, AppointmentStatuses.NoShow)
        ];
        _selectedStatusFilter = StatusFilterOptions[0];
    }

    public bool CanManageAppointments { get; }
    public bool IsMockDataSource => _appointmentService.IsMockDataSource;

    public ObservableCollection<AppointmentItemViewModel> DayAppointments { get; } = [];
    public ObservableCollection<WeekDayColumnViewModel> WeekDayHeaders { get; } = [];
    public ObservableCollection<WeekTimeRowViewModel> WeekTimeRows { get; } = [];
    public ObservableCollection<FreeSlotChip> AvailableSlotsForSelectedDay { get; } = [];
    public ObservableCollection<SpecialtyFilterOption> SpecialtyFilterOptions { get; }
    public ObservableCollection<DoctorFilterOption> DoctorFilterOptions { get; }
    public IReadOnlyList<StatusFilterOption> StatusFilterOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWeekView))]
    [NotifyPropertyChangedFor(nameof(PeriodHeading))]
    [NotifyPropertyChangedFor(nameof(WeekTitleHeading))]
    [NotifyPropertyChangedFor(nameof(PreviousButtonLabel))]
    [NotifyPropertyChangedFor(nameof(NextButtonLabel))]
    private bool _isDayView = true;

    public bool IsWeekView => !IsDayView;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeriodHeading))]
    [NotifyPropertyChangedFor(nameof(WeekTitleHeading))]
    [NotifyPropertyChangedFor(nameof(WeekDateRangeText))]
    [NotifyPropertyChangedFor(nameof(AvailableSlotsHeading))]
    private DateTime _selectedDate = DateTime.Today;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekTitleHeading))]
    private SpecialtyFilterOption? _selectedSpecialtyFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekTitleHeading))]
    private DoctorFilterOption? _selectedDoctorFilter;

    [ObservableProperty]
    private StatusFilterOption? _selectedStatusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedAppointment))]
    [NotifyPropertyChangedFor(nameof(HasNoSelectedAppointment))]
    [NotifyCanExecuteChangedFor(nameof(CheckInCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateAppointmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(RescheduleCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelAppointmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(MarkNoShowCommand))]
    private AppointmentItemViewModel? _selectedAppointment;

    public bool HasSelectedAppointment => SelectedAppointment is not null;
    public bool HasNoSelectedAppointment => SelectedAppointment is null;

    [ObservableProperty]
    private int _todayBadgeCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _totalCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _scheduledCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _checkedInCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _examinedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _noShowCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressPercent))]
    [NotifyPropertyChangedFor(nameof(ReceptionProgressText))]
    private int _cancelledCount;

    [ObservableProperty]
    private bool _isDayEmpty;

    [ObservableProperty]
    private bool _hasNoFreeSlots;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearFiltersCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPeriodCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPeriodCommand))]
    [NotifyCanExecuteChangedFor(nameof(GoToTodayCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckInCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateAppointmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(RescheduleCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelAppointmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(MarkNoShowCommand))]
    private bool _isBusy;

    public string PreviousButtonLabel => IsDayView ? "‹ Ngày trước" : "‹ Tuần trước";
    public string NextButtonLabel => IsDayView ? "Ngày sau ›" : "Tuần sau ›";

    public string PeriodHeading
    {
        get
        {
            var anchor = DateOnly.FromDateTime(SelectedDate);
            return $"{GetVietnameseDayOfWeek(anchor.DayOfWeek)}, {anchor:dd/MM/yyyy}";
        }
    }

    public string WeekDateRangeText
    {
        get
        {
            var start = GetWeekStart(DateOnly.FromDateTime(SelectedDate));
            var end = start.AddDays(6);
            return $"({start:dd/MM/yyyy} – {end:dd/MM/yyyy})";
        }
    }

    public string WeekTitleHeading
    {
        get
        {
            if (SelectedDoctorFilter?.DoctorId is not null)
            {
                return $"Lịch khám theo tuần: {SelectedDoctorFilter.DisplayName}";
            }

            if (SelectedSpecialtyFilter?.SpecialtyId is not null)
            {
                return $"Lịch khám theo tuần: Chuyên khoa {SelectedSpecialtyFilter.DisplayName}";
            }

            return "Lịch khám theo tuần: Toàn phòng khám";
        }
    }

    public string AvailableSlotsHeading => $"KHUNG TRỐNG NGÀY {SelectedDate:dd/MM}:";

    public double ReceptionProgressPercent
    {
        get
        {
            var activeTotal = TotalCount - CancelledCount;
            if (activeTotal <= 0)
            {
                return 0;
            }

            return Math.Round((double)(CheckedInCount + ExaminedCount) / activeTotal * 100.0, 1);
        }
    }

    public string ReceptionProgressText => $"{ReceptionProgressPercent:0.#}% hoàn tất";

    partial void OnSelectedDateChanged(DateTime value)
    {
        if (!_suppressReload && _lookupsLoaded && LoadCommand.CanExecute(null))
        {
            _ = LoadAppointmentsAsync(clearStatus: false);
        }
    }

    partial void OnSelectedSpecialtyFilterChanged(SpecialtyFilterOption? value)
    {
        if (!_lookupsLoaded)
        {
            return;
        }

        RebuildDoctorFilterOptions(value?.SpecialtyId);
        if (!_suppressReload && LoadCommand.CanExecute(null))
        {
            _ = LoadAppointmentsAsync(clearStatus: true);
        }
    }

    partial void OnSelectedDoctorFilterChanged(DoctorFilterOption? value)
    {
        if (!_suppressReload && _lookupsLoaded && LoadCommand.CanExecute(null))
        {
            _ = LoadAppointmentsAsync(clearStatus: true);
        }
    }

    partial void OnSelectedStatusFilterChanged(StatusFilterOption? value)
    {
        if (!_suppressReload && _lookupsLoaded && LoadCommand.CanExecute(null))
        {
            _ = LoadAppointmentsAsync(clearStatus: true);
        }
    }

    private bool CanExecuteActions() => !IsBusy;
    private bool CanCreateAppointment() => !IsBusy && CanManageAppointments;
    private bool CanCheckIn(AppointmentItemViewModel? item) =>
        !IsBusy && CanManageAppointments && (item ?? SelectedAppointment)?.CanCheckIn == true;
    private bool CanReschedule(AppointmentItemViewModel? item) =>
        !IsBusy && CanManageAppointments && (item ?? SelectedAppointment)?.CanReschedule == true;
    private bool CanCancel(AppointmentItemViewModel? item) =>
        !IsBusy && CanManageAppointments && (item ?? SelectedAppointment)?.CanCancel == true;
    private bool CanMarkNoShow(AppointmentItemViewModel? item) =>
        !IsBusy && CanManageAppointments && (item ?? SelectedAppointment)?.CanMarkNoShow == true;

    [RelayCommand]
    private async Task SwitchToDayViewAsync()
    {
        if (IsDayView)
        {
            return;
        }

        IsDayView = true;
        await LoadAppointmentsAsync(clearStatus: false);
    }

    [RelayCommand]
    private async Task SwitchToWeekViewAsync()
    {
        if (IsWeekView)
        {
            return;
        }

        IsDayView = false;
        await LoadAppointmentsAsync(clearStatus: false);
    }

    [RelayCommand]
    private void SelectAppointment(AppointmentItemViewModel? item)
    {
        if (item is not null)
        {
            SelectedAppointment = item;
        }
    }

    [RelayCommand]
    private async Task OpenDayFromHeaderAsync(WeekDayColumnViewModel? column)
    {
        if (column is null)
        {
            return;
        }

        _suppressReload = true;
        try
        {
            SelectedDate = column.Date.ToDateTime(TimeOnly.MinValue);
            IsDayView = true;
        }
        finally
        {
            _suppressReload = false;
        }

        await LoadAppointmentsAsync(clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task LoadAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadAppointmentsAsync(clearStatus: false);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task SearchAsync()
    {
        await EnsureLookupsLoadedAsync();
        await LoadAppointmentsAsync(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private async Task ClearFiltersAsync()
    {
        _suppressReload = true;
        try
        {
            SearchText = string.Empty;
            SelectedSpecialtyFilter = SpecialtyFilterOptions.FirstOrDefault();
            RebuildDoctorFilterOptions(null);
            SelectedDoctorFilter = DoctorFilterOptions.FirstOrDefault();
            SelectedStatusFilter = StatusFilterOptions[0];
        }
        finally
        {
            _suppressReload = false;
        }

        await LoadAppointmentsAsync(clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private void PreviousPeriod() => SelectedDate = SelectedDate.AddDays(IsDayView ? -1 : -7);

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private void NextPeriod() => SelectedDate = SelectedDate.AddDays(IsDayView ? 1 : 7);

    [RelayCommand(CanExecute = nameof(CanExecuteActions))]
    private void GoToToday() => SelectedDate = DateTime.Today;

    [RelayCommand(CanExecute = nameof(CanCheckIn))]
    private async Task CheckInAsync(AppointmentItemViewModel? item)
    {
        var target = item ?? SelectedAppointment;
        if (target is null || !target.CanCheckIn)
        {
            return;
        }

        await UpdateAppointmentStatusAsync(target, AppointmentStatuses.CheckedIn);
    }

    [RelayCommand(CanExecute = nameof(CanMarkNoShow))]
    private async Task MarkNoShowAsync(AppointmentItemViewModel? item)
    {
        var target = item ?? SelectedAppointment;
        if (target is null || !target.CanMarkNoShow)
        {
            return;
        }

        await UpdateAppointmentStatusAsync(target, AppointmentStatuses.NoShow);
    }

    [RelayCommand(CanExecute = nameof(CanCreateAppointment))]
    private async Task CreateAppointmentAsync()
    {
        await OpenCreateFlowAsync(suggestedStartTime: null);
    }

    [RelayCommand(CanExecute = nameof(CanReschedule))]
    private async Task RescheduleAsync(AppointmentItemViewModel? item)
    {
        var target = item ?? SelectedAppointment;
        if (target is null || !target.CanReschedule)
        {
            return;
        }

        await OpenRescheduleFlowAsync(target, suggestedStartTime: null);
    }

    [RelayCommand]
    private async Task RescheduleToFreeSlotAsync(FreeSlotChip? slot)
    {
        if (slot is null || !CanManageAppointments || IsBusy)
        {
            return;
        }

        if (SelectedAppointment is null || !SelectedAppointment.CanReschedule)
        {
            await OpenCreateFlowAsync(slot.StartDateTime);
            return;
        }

        await OpenRescheduleFlowAsync(SelectedAppointment, slot.StartDateTime);
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelAppointmentAsync(AppointmentItemViewModel? item)
    {
        var target = item ?? SelectedAppointment;
        if (target is null || !target.CanCancel)
        {
            return;
        }

        var message = _openCancelDialog(target.Model);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await LoadAppointmentsAsync(clearStatus: false);
    }

    private async Task OpenCreateFlowAsync(DateTime? suggestedStartTime)
    {
        await EnsureLookupsLoadedAsync();
        var preferredDoctorId = SelectedDoctorFilter?.DoctorId;
        var message = _openCreateDialog(_lookups, suggestedStartTime, preferredDoctorId);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await LoadAppointmentsAsync(clearStatus: false);
    }

    private async Task OpenRescheduleFlowAsync(AppointmentItemViewModel target, DateTime? suggestedStartTime)
    {
        await EnsureLookupsLoadedAsync();
        var message = _openRescheduleDialog(target.Model, _lookups, suggestedStartTime);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        IsError = false;
        StatusMessage = message;
        await LoadAppointmentsAsync(clearStatus: false);
    }

    private async Task UpdateAppointmentStatusAsync(AppointmentItemViewModel target, string newStatus)
    {
        IsBusy = true;
        try
        {
            var result = await _appointmentService.UpdateStatusAsync(target.AppointmentId, newStatus);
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

        await LoadAppointmentsAsync(clearStatus: false);
    }

    private async Task EnsureLookupsLoadedAsync()
    {
        if (_lookupsLoaded)
        {
            return;
        }

        try
        {
            _lookups = await _appointmentService.GetLookupsAsync();
            _suppressReload = true;
            try
            {
                SpecialtyFilterOptions.Clear();
                SpecialtyFilterOptions.Add(new SpecialtyFilterOption(null, "Tất cả chuyên khoa"));
                foreach (var specialty in _lookups.Specialties)
                {
                    SpecialtyFilterOptions.Add(new SpecialtyFilterOption(specialty.SpecialtyId, specialty.Name));
                }

                SelectedSpecialtyFilter = SpecialtyFilterOptions[0];
                RebuildDoctorFilterOptions(null);
            }
            finally
            {
                _suppressReload = false;
            }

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
            StatusMessage = "Không thể tải danh mục chuyên khoa và bác sĩ.";
        }
    }

    private void RebuildDoctorFilterOptions(int? specialtyId)
    {
        var previousDoctorId = SelectedDoctorFilter?.DoctorId;
        DoctorFilterOptions.Clear();
        DoctorFilterOptions.Add(new DoctorFilterOption(null, "Tất cả bác sĩ"));

        var doctors = specialtyId.HasValue
            ? _lookups.Doctors.Where(d => d.SpecialtyId == specialtyId.Value)
            : _lookups.Doctors;

        foreach (var doctor in doctors)
        {
            DoctorFilterOptions.Add(new DoctorFilterOption(doctor.DoctorId, doctor.FullName));
        }

        SelectedDoctorFilter = DoctorFilterOptions.FirstOrDefault(d => d.DoctorId == previousDoctorId)
            ?? DoctorFilterOptions[0];
    }

    private async Task LoadAppointmentsAsync(bool clearStatus)
    {
        IsBusy = true;
        if (clearStatus)
        {
            StatusMessage = string.Empty;
            IsError = false;
        }

        try
        {
            var previousSelectedId = SelectedAppointment?.AppointmentId;
            var anchor = DateOnly.FromDateTime(SelectedDate);
            var startDate = IsDayView ? anchor : GetWeekStart(anchor);
            var endDate = IsDayView ? anchor : startDate.AddDays(6);

            var query = new AppointmentQuery(
                startDate,
                endDate,
                SelectedSpecialtyFilter?.SpecialtyId,
                SelectedDoctorFilter?.DoctorId,
                SelectedStatusFilter?.Status,
                SearchText);

            var items = await _appointmentService.GetAppointmentsAsync(query);
            var viewModels = items.Select(i => new AppointmentItemViewModel(i, CanManageAppointments)).ToList();

            var today = DateOnly.FromDateTime(DateTime.Today);
            var todayItems = await _appointmentService.GetAppointmentsAsync(new AppointmentQuery(today, today));
            TodayBadgeCount = todayItems.Count;

            DayAppointments.Clear();
            foreach (var vm in viewModels)
            {
                DayAppointments.Add(vm);
            }

            IsDayEmpty = DayAppointments.Count == 0;

            var freeWindows = IsWeekView
                ? await LoadFreeWindowsAsync(anchor, startDate, endDate)
                : [];
            RebuildWeekGrid(startDate, anchor, viewModels, freeWindows);

            SelectedAppointment = viewModels.FirstOrDefault(x => x.AppointmentId == previousSelectedId)
                ?? viewModels.FirstOrDefault();

            TotalCount = viewModels.Count;
            ScheduledCount = viewModels.Count(x => x.IsScheduled);
            CheckedInCount = viewModels.Count(x => x.IsCheckedIn);
            ExaminedCount = viewModels.Count(x => x.IsExamined);
            NoShowCount = viewModels.Count(x => x.IsNoShow);
            CancelledCount = viewModels.Count(x => x.IsCancelled);
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
            DayAppointments.Clear();
            WeekDayHeaders.Clear();
            WeekTimeRows.Clear();
            AvailableSlotsForSelectedDay.Clear();
            SelectedAppointment = null;
            IsDayEmpty = true;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải danh sách lịch hẹn. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Khung "trống" trên lưới tuần chỉ có ý nghĩa khi có ít nhất một bác sĩ (theo bộ lọc hiện tại) đang trong ca và chưa kín lịch.
    // Chỉ tải cho ngày đang chọn và hôm nay, vì chỉ hai ngày này được tô gợi ý khung trống.
    private async Task<Dictionary<DateOnly, List<(TimeOnly Start, TimeOnly End)>>> LoadFreeWindowsAsync(
        DateOnly anchor,
        DateOnly weekStart,
        DateOnly weekEnd)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var doctors = _lookups.Doctors
            .Where(d => (SelectedSpecialtyFilter?.SpecialtyId is not { } specialtyId || d.SpecialtyId == specialtyId)
                        && (SelectedDoctorFilter?.DoctorId is not { } doctorId || d.DoctorId == doctorId))
            .ToList();

        var windows = new Dictionary<DateOnly, List<(TimeOnly Start, TimeOnly End)>>();
        foreach (var date in new[] { anchor, today }.Distinct().Where(d => d >= today && d >= weekStart && d <= weekEnd))
        {
            var list = new List<(TimeOnly Start, TimeOnly End)>();
            foreach (var doctor in doctors)
            {
                var slots = await _appointmentService.GetDoctorScheduleSlotsAsync(doctor.DoctorId, date);
                list.AddRange(slots.Where(s => s.IsAvailable).Select(s => (s.StartTime, s.EndTime)));
            }

            windows[date] = list;
        }

        return windows;
    }

    private void RebuildWeekGrid(
        DateOnly weekStart,
        DateOnly selectedAnchor,
        List<AppointmentItemViewModel> weekItems,
        IReadOnlyDictionary<DateOnly, List<(TimeOnly Start, TimeOnly End)>> freeWindows)
    {
        WeekDayHeaders.Clear();
        WeekTimeRows.Clear();
        AvailableSlotsForSelectedDay.Clear();

        if (!IsWeekView)
        {
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var earliestStartToday = TimeOnly.FromDateTime(DateTime.Now.AddMinutes(-5));

        bool HasFreeDoctor(DateOnly date, TimeOnly start) =>
            (date > today || start >= earliestStartToday)
            && freeWindows.TryGetValue(date, out var windows)
            && windows.Any(w => w.Start <= start && start.AddMinutes(20) <= w.End);

        var weekDates = Enumerable.Range(0, 7).Select(offset => weekStart.AddDays(offset)).ToList();

        foreach (var date in weekDates)
        {
            var count = weekItems.Count(a => DateOnly.FromDateTime(a.Model.StartTime) == date);
            WeekDayHeaders.Add(new WeekDayColumnViewModel(date, count));
        }

        void AddSlotRows((TimeOnly Start, TimeOnly End, string DurationLabel)[] slots)
        {
            foreach (var slot in slots)
            {
                var cells = new List<WeekGridCellViewModel>(7);
                foreach (var date in weekDates)
                {
                    var matching = weekItems
                        .Where(a =>
                        {
                            var apptDate = DateOnly.FromDateTime(a.Model.StartTime);
                            var apptTime = TimeOnly.FromDateTime(a.Model.StartTime);
                            return apptDate == date && apptTime >= slot.Start && apptTime < slot.End;
                        })
                        .ToList();

                    var isSelectedOrToday = date == selectedAnchor || date == today;
                    var isNotPast = date >= today;
                    var isFreeHighlight = matching.Count == 0 && isSelectedOrToday && isNotPast && HasFreeDoctor(date, slot.Start);
                    var freeChip = isFreeHighlight ? new FreeSlotChip(date, slot.Start, 20) : null;

                    if (date == selectedAnchor && matching.Count == 0 && date >= today && HasFreeDoctor(date, slot.Start))
                    {
                        AvailableSlotsForSelectedDay.Add(new FreeSlotChip(date, slot.Start, 20));
                    }

                    cells.Add(new WeekGridCellViewModel(date, slot.Start, matching, date == today, freeChip));
                }

                WeekTimeRows.Add(new WeekTimeRowViewModel(
                    slot.Start.ToString("HH:mm"),
                    slot.DurationLabel,
                    isLunchBreak: false,
                    breakCaption: string.Empty,
                    cells));
            }
        }

        AddSlotRows(MorningSlots);
        WeekTimeRows.Add(new WeekTimeRowViewModel(
            "11:30 – 13:30",
            string.Empty,
            isLunchBreak: true,
            breakCaption: "Nghỉ trưa & Khử khuẩn phòng khám tiêu chuẩn",
            []));
        AddSlotRows(AfternoonSlots);
        HasNoFreeSlots = AvailableSlotsForSelectedDay.Count == 0;
    }

    private static DateOnly GetWeekStart(DateOnly date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(-offset);
    }

    private static string GetVietnameseDayOfWeek(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ Hai",
        DayOfWeek.Tuesday => "Thứ Ba",
        DayOfWeek.Wednesday => "Thứ Tư",
        DayOfWeek.Thursday => "Thứ Năm",
        DayOfWeek.Friday => "Thứ Sáu",
        DayOfWeek.Saturday => "Thứ Bảy",
        DayOfWeek.Sunday => "Chủ Nhật",
        _ => string.Empty
    };
}
