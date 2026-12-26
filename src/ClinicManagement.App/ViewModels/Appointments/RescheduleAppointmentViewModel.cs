using System.Collections;
using System.ComponentModel;
using ClinicManagement.App.Services.Appointments;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Appointments;

public partial class RescheduleAppointmentViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly IAppointmentService _appointmentService;
    private readonly AppointmentListItem _existing;
    private readonly Action<string>? _onRescheduled;
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    public RescheduleAppointmentViewModel(
        IAppointmentService appointmentService,
        AppointmentListItem existing,
        AppointmentLookups lookups,
        DateTime? suggestedStartTime = null,
        Action<string>? onRescheduled = null)
    {
        _appointmentService = appointmentService ?? throw new ArgumentNullException(nameof(appointmentService));
        _existing = existing ?? throw new ArgumentNullException(nameof(existing));
        ArgumentNullException.ThrowIfNull(lookups);
        _onRescheduled = onRescheduled;

        Doctors = lookups.Doctors;
        TimeSlots = BuildTimeSlots();
        Durations =
        [
            new DurationOption(15, "15 phút"),
            new DurationOption(20, "20 phút (Mặc định)"),
            new DurationOption(30, "30 phút"),
            new DurationOption(45, "45 phút"),
            new DurationOption(60, "60 phút")
        ];

        _selectedDoctor = Doctors.FirstOrDefault(d => d.DoctorId == existing.DoctorId) ?? Doctors.FirstOrDefault();

        var initialStart = suggestedStartTime ?? existing.StartTime;
        _newDate = initialStart.Date < DateTime.Today ? DateTime.Today : initialStart.Date;

        var startTimeOnly = TimeOnly.FromDateTime(initialStart);
        _selectedTimeSlot = TimeSlots.FirstOrDefault(s => s.Time == startTimeOnly)
            ?? TimeSlots.FirstOrDefault(s => s.Time >= startTimeOnly)
            ?? TimeSlots[0];

        var currentDuration = (int)Math.Round((existing.EndTime - existing.StartTime).TotalMinutes);
        _selectedDuration = Durations.FirstOrDefault(d => d.Minutes == currentDuration) ?? Durations[1];
        _reason = existing.Reason;
    }

    public string AppointmentCode => _existing.AppointmentCode;
    public string PatientCode => _existing.PatientCode;
    public string PatientName => _existing.PatientName;
    public string PatientAgeGender => $"({_existing.PatientAge} tuổi - {_existing.PatientGender})";
    public string PatientPhone => _existing.PatientPhone;
    public string PatientTierName => _existing.PatientTierName;
    public bool IsVipPatient => _existing.PatientTierDiscountPercent > 0;
    public string CurrentTimeSummary => $"{_existing.StartTime:HH:mm} – {_existing.EndTime:HH:mm}, {_existing.StartTime:dd/MM/yyyy}";
    public string CurrentDoctorSummary => $"{_existing.DoctorName} ({_existing.SpecialtyName})";

    public IReadOnlyList<DoctorOption> Doctors { get; }
    public IReadOnlyList<TimeSlotOption> TimeSlots { get; }
    public IReadOnlyList<DurationOption> Durations { get; }

    [ObservableProperty]
    private DoctorOption? _selectedDoctor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private DateTime? _newDate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private TimeSlotOption? _selectedTimeSlot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedScheduleDisplay))]
    private DurationOption? _selectedDuration;

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public string DoctorError => GetFieldError(nameof(SelectedDoctor));
    public string DateError => GetFieldError(nameof(NewDate));
    public string ReasonError => GetFieldError(nameof(Reason));

    public string EstimatedScheduleDisplay
    {
        get
        {
            if (!NewDate.HasValue || SelectedTimeSlot is null || SelectedDuration is null)
            {
                return "Chưa xác định khung giờ mới";
            }

            var start = NewDate.Value.Date.Add(SelectedTimeSlot.Time.ToTimeSpan());
            var end = start.AddMinutes(SelectedDuration.Minutes);
            return $"{start:HH:mm} – {end:HH:mm}, ngày {start:dd/MM/yyyy} ({SelectedDuration.Minutes} phút)";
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

    partial void OnSelectedDoctorChanged(DoctorOption? value) => ClearFieldError(nameof(SelectedDoctor), nameof(DoctorError));
    partial void OnNewDateChanged(DateTime? value) => ClearFieldError(nameof(NewDate), nameof(DateError));
    partial void OnReasonChanged(string value) => ClearFieldError(nameof(Reason), nameof(ReasonError));

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        FormError = string.Empty;
        if (!Validate())
        {
            return;
        }

        var start = NewDate!.Value.Date.Add(SelectedTimeSlot!.Time.ToTimeSpan());
        var end = start.AddMinutes(SelectedDuration!.Minutes);

        IsBusy = true;
        try
        {
            var request = new RescheduleAppointmentRequest(
                _existing.AppointmentId,
                SelectedDoctor!.DoctorId,
                start,
                end,
                Reason.Trim());

            var result = await _appointmentService.RescheduleAsync(request);
            if (result.Succeeded)
            {
                _onRescheduled?.Invoke(result.Message);
                return;
            }

            FormError = result.Message;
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

    private bool Validate()
    {
        SetFieldError(
            nameof(SelectedDoctor),
            nameof(DoctorError),
            SelectedDoctor is null ? "Vui lòng chọn bác sĩ." : string.Empty);

        SetFieldError(
            nameof(NewDate),
            nameof(DateError),
            !NewDate.HasValue
                ? "Vui lòng chọn ngày hẹn mới."
                : NewDate.Value.Date < DateTime.Today
                    ? "Ngày hẹn mới không được ở trong quá khứ."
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

    private static IReadOnlyList<TimeSlotOption> BuildTimeSlots()
    {
        var slots = new List<TimeSlotOption>();
        // Ca do Admin xếp có thể bắt đầu/kết thúc ở bất kỳ giờ nào; server mới là nơi kiểm tra BR-02.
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
