using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using ClinicManagement.App.Services.Appointments;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Appointments;

public partial class DoctorSlotChipViewModel : ObservableObject
{
    public DoctorSlotChipViewModel(DoctorScheduleSlot slot, bool isPastSlot)
    {
        Slot = slot ?? throw new ArgumentNullException(nameof(slot));
        IsPastSlot = isPastSlot;
    }

    public DoctorScheduleSlot Slot { get; }
    public TimeOnly StartTime => Slot.StartTime;
    public TimeOnly EndTime => Slot.EndTime;
    public string StartLabel => Slot.StartLabel;
    public string TimeRangeLabel => Slot.TimeRangeLabel;
    public bool IsBooked => Slot.IsBooked;
    public bool IsOutsideShift => !Slot.IsWithinApprovedShift;
    public bool IsPastSlot { get; }
    public bool IsSelectable => Slot.IsAvailable && !IsPastSlot;

    public string StatusTooltip => IsOutsideShift
        ? (Slot.ConflictSummary ?? "Ngoài ca làm việc được duyệt (BR-02).")
        : IsBooked
            ? (Slot.ConflictSummary ?? "Bác sĩ đã có lịch hẹn trong khung giờ này (BR-01).")
            : IsPastSlot
                ? "Khung giờ đã qua — không thể đặt lịch trong quá khứ (BR-02)."
                : $"Khung trống {TimeRangeLabel} — nhấp để chọn nhanh";

    [ObservableProperty]
    private bool _isSelected;
}

public partial class CreateAppointmentViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly IAppointmentService _appointmentService;
    private readonly IReadOnlyList<DoctorOption> _allDoctors;
    private readonly int? _preselectedPatientId;
    private readonly Action<string>? _onCreated;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);
    private bool _isInitialized;
    private bool _suppressSlotReload;
    private int _slotLoadSequence;

    public CreateAppointmentViewModel(
        IAppointmentService appointmentService,
        AppointmentLookups lookups,
        DateTime? suggestedStartTime = null,
        int? preselectedDoctorId = null,
        int? preselectedPatientId = null,
        Action<string>? onCreated = null)
    {
        _appointmentService = appointmentService ?? throw new ArgumentNullException(nameof(appointmentService));
        ArgumentNullException.ThrowIfNull(lookups);
        _allDoctors = lookups.Doctors;
        _preselectedPatientId = preselectedPatientId;
        _onCreated = onCreated;

        SpecialtyOptions = [new SpecialtyFilterOption(null, "Tất cả chuyên khoa")];
        foreach (var spec in lookups.Specialties)
        {
            SpecialtyOptions.Add(new SpecialtyFilterOption(spec.SpecialtyId, spec.Name));
        }

        TimeSlots = BuildTimeSlots();
        Durations =
        [
            new DurationOption(15, "15 phút"),
            new DurationOption(20, "20 phút (Mặc định)"),
            new DurationOption(30, "30 phút"),
            new DurationOption(45, "45 phút"),
            new DurationOption(60, "60 phút")
        ];

        var preselectedDoctor = preselectedDoctorId.HasValue
            ? _allDoctors.FirstOrDefault(d => d.DoctorId == preselectedDoctorId.Value)
            : null;

        _selectedSpecialty = preselectedDoctor is not null
            ? SpecialtyOptions.FirstOrDefault(s => s.SpecialtyId == preselectedDoctor.SpecialtyId) ?? SpecialtyOptions[0]
            : SpecialtyOptions[0];

        RebuildDoctorOptions(_selectedSpecialty?.SpecialtyId, preselectedDoctor?.DoctorId);

        var initialStart = suggestedStartTime ?? GetDefaultNextSlotStart();
        _appointmentDate = initialStart.Date < DateTime.Today ? DateTime.Today : initialStart.Date;

        var startTimeOnly = TimeOnly.FromDateTime(initialStart);
        _selectedTimeSlot = TimeSlots.FirstOrDefault(s => s.Time == startTimeOnly)
            ?? TimeSlots.FirstOrDefault(s => s.Time >= startTimeOnly)
            ?? TimeSlots[0];

        _selectedDuration = Durations[2]; // 30 phút
    }

    public ObservableCollection<AppointmentPatientOption> PatientOptions { get; } = [];
    public ObservableCollection<SpecialtyFilterOption> SpecialtyOptions { get; }
    public ObservableCollection<DoctorOption> DoctorOptions { get; } = [];
    public ObservableCollection<DoctorSlotChipViewModel> DoctorSlots { get; } = [];

    public IReadOnlyList<TimeSlotOption> TimeSlots { get; }
    public IReadOnlyList<DurationOption> Durations { get; }

    [ObservableProperty]
    private string _patientSearchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedPatient))]
    [NotifyPropertyChangedFor(nameof(HasSelectedPatientInsurance))]
    private AppointmentPatientOption? _selectedPatient;

    public bool HasSelectedPatient => SelectedPatient is not null;
    public bool HasSelectedPatientInsurance => !string.IsNullOrWhiteSpace(SelectedPatient?.InsuranceSummary);

    [ObservableProperty]
    private SpecialtyFilterOption? _selectedSpecialty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private DoctorOption? _selectedDoctor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private DateTime? _appointmentDate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private TimeSlotOption? _selectedTimeSlot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private DurationOption? _selectedDuration;

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private string _scheduleCheckMessage = "Đang kiểm tra lịch làm việc bác sĩ...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScheduleWarning))]
    private bool _isScheduleValid = true;

    public bool HasScheduleWarning => !IsScheduleValid;

    [ObservableProperty]
    private string _slotSummaryCaption = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public string PatientError => GetFieldError(nameof(SelectedPatient));
    public string DoctorError => GetFieldError(nameof(SelectedDoctor));
    public string DateError => GetFieldError(nameof(AppointmentDate));
    public string ReasonError => GetFieldError(nameof(Reason));

    public string EstimatedScheduleDisplay
    {
        get
        {
            if (!AppointmentDate.HasValue || SelectedTimeSlot is null || SelectedDuration is null)
            {
                return "Chưa xác định khung giờ hẹn";
            }

            var start = AppointmentDate.Value.Date.Add(SelectedTimeSlot.Time.ToTimeSpan());
            var end = start.AddMinutes(SelectedDuration.Minutes);
            var doctorText = SelectedDoctor is not null ? $" • {SelectedDoctor.FullName}" : string.Empty;
            return $"{start:HH:mm} – {end:HH:mm}, ngày {start:dd/MM/yyyy} ({SelectedDuration.Minutes} phút){doctorText}";
        }
    }

    public bool HasErrors => _errors.Count > 0;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return _errors.Values.ToArray();
        }

        return _errors.TryGetValue(propertyName, out var message)
            ? new[] { message }
            : Array.Empty<string>();
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        await RefreshPatientsAsync(_preselectedPatientId);
        await ReloadDoctorSlotsAsync();
    }

    partial void OnPatientSearchTextChanged(string value)
    {
        if (_isInitialized)
        {
            _ = RefreshPatientsAsync(SelectedPatient?.PatientId);
        }
    }

    partial void OnSelectedPatientChanged(AppointmentPatientOption? value) =>
        ClearFieldError(nameof(SelectedPatient), nameof(PatientError));

    partial void OnSelectedSpecialtyChanged(SpecialtyFilterOption? value)
    {
        var previousDoctorId = SelectedDoctor?.DoctorId;
        _suppressSlotReload = true;
        try
        {
            RebuildDoctorOptions(value?.SpecialtyId, previousDoctorId);
        }
        finally
        {
            _suppressSlotReload = false;
        }

        if (_isInitialized)
        {
            _ = ReloadDoctorSlotsAsync();
        }
    }

    partial void OnSelectedDoctorChanged(DoctorOption? value)
    {
        ClearFieldError(nameof(SelectedDoctor), nameof(DoctorError));
        if (_isInitialized && !_suppressSlotReload)
        {
            _ = ReloadDoctorSlotsAsync();
        }
    }

    partial void OnAppointmentDateChanged(DateTime? value)
    {
        ClearFieldError(nameof(AppointmentDate), nameof(DateError));
        if (_isInitialized && !_suppressSlotReload)
        {
            _ = ReloadDoctorSlotsAsync();
        }
    }

    partial void OnSelectedTimeSlotChanged(TimeSlotOption? value)
    {
        FormError = string.Empty;
        SyncSlotSelectionAndValidate();
    }

    partial void OnSelectedDurationChanged(DurationOption? value)
    {
        FormError = string.Empty;
        SyncSlotSelectionAndValidate();
    }

    partial void OnReasonChanged(string value) =>
        ClearFieldError(nameof(Reason), nameof(ReasonError));

    [RelayCommand]
    private void SelectSlot(DoctorSlotChipViewModel? chip)
    {
        if (chip is null || !chip.IsSelectable)
        {
            return;
        }

        var match = TimeSlots.FirstOrDefault(s => s.Time == chip.StartTime);
        if (match is not null)
        {
            SelectedTimeSlot = match;
        }
    }

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        FormError = string.Empty;
        if (!Validate())
        {
            return;
        }

        var start = AppointmentDate!.Value.Date.Add(SelectedTimeSlot!.Time.ToTimeSpan());
        var end = start.AddMinutes(SelectedDuration!.Minutes);

        IsBusy = true;
        try
        {
            var request = new CreateAppointmentRequest(
                SelectedPatient!.PatientId,
                SelectedDoctor!.DoctorId,
                start,
                end,
                Reason.Trim());

            var result = await _appointmentService.CreateAppointmentAsync(request);
            if (result.Succeeded)
            {
                _onCreated?.Invoke(result.Message);
                return;
            }

            FormError = result.Message;
            await ReloadDoctorSlotsAsync();
        }
        catch (UnauthorizedAccessException ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshPatientsAsync(int? preferredPatientId)
    {
        try
        {
            var list = await _appointmentService.SearchPatientsAsync(PatientSearchText);
            PatientOptions.Clear();
            foreach (var p in list)
            {
                PatientOptions.Add(p);
            }

            if (preferredPatientId.HasValue)
            {
                SelectedPatient = PatientOptions.FirstOrDefault(p => p.PatientId == preferredPatientId.Value)
                    ?? PatientOptions.FirstOrDefault();
            }
            else if (SelectedPatient is null || !PatientOptions.Any(p => p.PatientId == SelectedPatient.PatientId))
            {
                SelectedPatient = PatientOptions.FirstOrDefault();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            FormError = ex.Message;
        }
    }

    private async Task ReloadDoctorSlotsAsync()
    {
        var sequence = ++_slotLoadSequence;
        DoctorSlots.Clear();

        if (SelectedDoctor is null || !AppointmentDate.HasValue)
        {
            SlotSummaryCaption = "Chọn bác sĩ và ngày khám để xem khung giờ trống.";
            SyncSlotSelectionAndValidate();
            return;
        }

        var date = DateOnly.FromDateTime(AppointmentDate.Value.Date);
        try
        {
            var slots = await _appointmentService.GetDoctorScheduleSlotsAsync(SelectedDoctor.DoctorId, date);
            if (sequence != _slotLoadSequence)
            {
                return;
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var nowTime = TimeOnly.FromDateTime(DateTime.Now.AddMinutes(-5));

            foreach (var slot in slots)
            {
                var isPast = date < today || (date == today && slot.StartTime < nowTime);
                DoctorSlots.Add(new DoctorSlotChipViewModel(slot, isPast));
            }

            var availableCount = DoctorSlots.Count(s => s.IsSelectable);
            var bookedCount = DoctorSlots.Count(s => s.IsBooked);
            SlotSummaryCaption = $"{availableCount} trống • {bookedCount} đã đặt";

            SyncSlotSelectionAndValidate();
        }
        catch (UnauthorizedAccessException ex)
        {
            FormError = ex.Message;
        }
    }

    private void SyncSlotSelectionAndValidate()
    {
        var selectedStart = SelectedTimeSlot?.Time;
        var selectedEnd = (selectedStart.HasValue && SelectedDuration is not null)
            ? selectedStart.Value.AddMinutes(SelectedDuration.Minutes)
            : (TimeOnly?)null;

        foreach (var chip in DoctorSlots)
        {
            chip.IsSelected = selectedStart.HasValue && chip.StartTime == selectedStart.Value;
        }

        if (SelectedDoctor is null || !AppointmentDate.HasValue || !selectedStart.HasValue || !selectedEnd.HasValue)
        {
            IsScheduleValid = false;
            ScheduleCheckMessage = "Vui lòng chọn đầy đủ bác sĩ, ngày khám và khung giờ.";
            return;
        }

        var startDt = AppointmentDate.Value.Date.Add(selectedStart.Value.ToTimeSpan());
        var endDt = startDt.AddMinutes(SelectedDuration!.Minutes);

        if (startDt < DateTime.Now.AddMinutes(-5))
        {
            IsScheduleValid = false;
            ScheduleCheckMessage = "Khung giờ đã qua — không thể đặt lịch hẹn trong quá khứ (BR-02).";
            return;
        }

        if (DoctorSlots.Count > 0 && DoctorSlots.All(s => s.IsOutsideShift))
        {
            IsScheduleValid = false;
            ScheduleCheckMessage = DoctorSlots[0].Slot.ConflictSummary
                ?? "Bác sĩ không có ca làm việc được duyệt trong ngày này (BR-02 / BR-16).";
            return;
        }

        // Check overlap with booked slots
        var overlappingBooked = DoctorSlots.FirstOrDefault(s =>
            s.IsBooked &&
            selectedStart.Value < s.EndTime &&
            selectedEnd.Value > s.StartTime);

        if (overlappingBooked is not null)
        {
            IsScheduleValid = false;
            ScheduleCheckMessage = $"Cảnh báo trùng lịch bác sĩ (BR-01): {overlappingBooked.Slot.ConflictSummary}.";
            return;
        }

        // BR-02: khoảng đã chọn phải nằm trọn trong các slot thuộc ca đã duyệt do service trả về
        // (không viết cứng giờ sáng/chiều/nghỉ trưa — ca của bác sĩ do Admin xếp, ví dụ 13:00–17:00).
        if (DoctorSlots.Count > 0 && !IsCoveredByShiftSlots(selectedStart.Value, selectedEnd.Value))
        {
            IsScheduleValid = false;
            ScheduleCheckMessage = "Khung giờ đã chọn nằm ngoài ca làm việc được duyệt của bác sĩ (BR-02 / BR-16).";
            return;
        }

        IsScheduleValid = true;
        ScheduleCheckMessage = $"Khung giờ hợp lệ ({startDt:HH:mm}–{endDt:HH:mm}) — bác sĩ còn trống và nằm trong ca trực.";
    }

    // Slot liền kề nhau theo lưới 30 phút; khoảng [start, end) hợp lệ khi mỗi thời điểm đều rơi vào một slot thuộc ca đã duyệt.
    private bool IsCoveredByShiftSlots(TimeOnly start, TimeOnly end)
    {
        var cursor = start;
        while (cursor < end)
        {
            var slot = DoctorSlots.FirstOrDefault(s =>
                !s.IsOutsideShift && s.StartTime <= cursor && cursor < s.EndTime);
            if (slot is null)
            {
                return false;
            }

            cursor = slot.EndTime;
        }

        return true;
    }

    private void RebuildDoctorOptions(int? specialtyId, int? preferredDoctorId)
    {
        DoctorOptions.Clear();
        IEnumerable<DoctorOption> filtered = specialtyId.HasValue
            ? _allDoctors.Where(d => d.SpecialtyId == specialtyId.Value)
            : _allDoctors;

        foreach (var doc in filtered)
        {
            DoctorOptions.Add(doc);
        }

        SelectedDoctor = preferredDoctorId.HasValue
            ? DoctorOptions.FirstOrDefault(d => d.DoctorId == preferredDoctorId.Value) ?? DoctorOptions.FirstOrDefault()
            : DoctorOptions.FirstOrDefault();
    }

    private bool Validate()
    {
        SetFieldError(
            nameof(SelectedPatient),
            nameof(PatientError),
            SelectedPatient is null ? "Vui lòng chọn bệnh nhân." : string.Empty);

        SetFieldError(
            nameof(SelectedDoctor),
            nameof(DoctorError),
            SelectedDoctor is null ? "Vui lòng chọn bác sĩ phụ trách." : string.Empty);

        SetFieldError(
            nameof(AppointmentDate),
            nameof(DateError),
            !AppointmentDate.HasValue
                ? "Vui lòng chọn ngày hẹn khám."
                : AppointmentDate.Value.Date < DateTime.Today
                    ? "Ngày hẹn khám không được ở trong quá khứ (BR-02)."
                    : string.Empty);

        var trimmedReason = Reason?.Trim() ?? string.Empty;
        SetFieldError(
            nameof(Reason),
            nameof(ReasonError),
            trimmedReason.Length == 0
                ? "Vui lòng nhập lý do khám."
                : trimmedReason.Length > 200
                    ? "Lý do khám tối đa 200 ký tự."
                    : string.Empty);

        return !HasErrors;
    }

    private static DateTime GetDefaultNextSlotStart()
    {
        var now = DateTime.Now;
        var candidateDate = now.Date;

        // If today is Sunday or after 16:30, suggest next Monday / tomorrow at 08:00
        if (candidateDate.DayOfWeek == DayOfWeek.Sunday)
        {
            return candidateDate.AddDays(1).AddHours(8);
        }

        var nextMinutes = ((now.Minute / 30) + 1) * 30;
        var candidate = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddMinutes(nextMinutes);
        var time = TimeOnly.FromDateTime(candidate);

        if (time < new TimeOnly(7, 30))
        {
            return candidateDate.AddHours(8);
        }

        if (time >= new TimeOnly(11, 30) && time < new TimeOnly(13, 30))
        {
            return candidateDate.AddHours(13).AddMinutes(30);
        }

        if (time >= new TimeOnly(16, 30))
        {
            var nextDay = candidateDate.AddDays(1);
            if (nextDay.DayOfWeek == DayOfWeek.Sunday)
            {
                nextDay = nextDay.AddDays(1);
            }

            return nextDay.AddHours(8);
        }

        return candidate;
    }

    private static IReadOnlyList<TimeSlotOption> BuildTimeSlots()
    {
        var slots = new List<TimeSlotOption>();
        // Ca do Admin xếp có thể bắt đầu/kết thúc ở bất kỳ giờ nào; tính hợp lệ do slot của bác sĩ quyết định, không phải danh sách này.
        var current = new TimeOnly(6, 0);
        var last = new TimeOnly(21, 45);
        while (current <= last)
        {
            slots.Add(new TimeSlotOption(current));
            current = current.AddMinutes(15);
        }

        return slots;
    }

    private string GetFieldError(string propertyName) =>
        _errors.TryGetValue(propertyName, out var message) ? message : string.Empty;

    private void SetFieldError(string propertyName, string errorPropertyName, string errorMessage)
    {
        if (string.IsNullOrEmpty(errorMessage))
        {
            ClearFieldError(propertyName, errorPropertyName);
            return;
        }

        _errors[propertyName] = errorMessage;
        OnPropertyChanged(errorPropertyName);
        OnPropertyChanged(nameof(HasErrors));
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
    }

    private void ClearFieldError(string propertyName, string errorPropertyName)
    {
        if (_errors.Remove(propertyName))
        {
            OnPropertyChanged(errorPropertyName);
            OnPropertyChanged(nameof(HasErrors));
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
        }

        FormError = string.Empty;
    }
}
