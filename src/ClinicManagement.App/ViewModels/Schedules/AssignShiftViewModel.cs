using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed record ScheduleFilterOption<T>(string Label, T Value);

public sealed partial class AssignShiftViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly string _approverName;
    private readonly Action<WorkShiftItem, string> _onCreated;

    public AssignShiftViewModel(
        IWorkScheduleService scheduleService,
        IReadOnlyList<ScheduleDoctorOption> doctors,
        string approverName,
        DateOnly defaultDate,
        Action<WorkShiftItem, string> onCreated)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        _approverName = approverName;
        _onCreated = onCreated ?? throw new ArgumentNullException(nameof(onCreated));

        Doctors = doctors;
        TimeSlots = BuildTimeSlots();
        SelectedDoctor = Doctors.FirstOrDefault();
        WorkDate = defaultDate.ToDateTime(TimeOnly.MinValue);
        SelectedStartTime = "07:30";
        SelectedEndTime = "11:30";
    }

    public IReadOnlyList<ScheduleDoctorOption> Doctors { get; }
    public IReadOnlyList<string> TimeSlots { get; }

    [ObservableProperty]
    private ScheduleDoctorOption? _selectedDoctor;

    [ObservableProperty]
    private DateTime? _workDate;

    [ObservableProperty]
    private string _selectedStartTime = "07:30";

    [ObservableProperty]
    private string _selectedEndTime = "11:30";

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    [RelayCommand]
    private void ApplyMorningPreset()
    {
        SelectedStartTime = "07:30";
        SelectedEndTime = "11:30";
    }

    [RelayCommand]
    private void ApplyAfternoonPreset()
    {
        SelectedStartTime = "13:00";
        SelectedEndTime = "17:00";
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        FormError = string.Empty;
        if (SelectedDoctor is null)
        {
            FormError = "Vui lòng chọn bác sĩ cần xếp ca.";
            return;
        }

        if (!WorkDate.HasValue)
        {
            FormError = "Vui lòng chọn ngày làm việc.";
            return;
        }

        if (!TimeOnly.TryParse(SelectedStartTime, out var start) || !TimeOnly.TryParse(SelectedEndTime, out var end))
        {
            FormError = "Khung giờ không hợp lệ.";
            return;
        }

        if (end <= start)
        {
            FormError = "Giờ kết thúc ca phải lớn hơn giờ bắt đầu.";
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _scheduleService.CreateShiftAsync(new CreateWorkShiftRequest(
                DoctorId: SelectedDoctor.DoctorId,
                WorkDate: DateOnly.FromDateTime(WorkDate.Value),
                StartTime: start,
                EndTime: end,
                ApprovedByName: _approverName));

            if (!result.Succeeded || result.Data is null)
            {
                FormError = result.Message;
                return;
            }

            _onCreated(result.Data, result.Message);
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    internal static IReadOnlyList<string> BuildTimeSlots()
    {
        var list = new List<string>();
        for (var hour = 7; hour <= 20; hour++)
        {
            list.Add($"{hour:D2}:00");
            if (hour < 20)
            {
                list.Add($"{hour:D2}:30");
            }
        }

        return list;
    }
}
