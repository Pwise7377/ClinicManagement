using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed partial class ShiftChangeRequestViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly Action<WorkShiftItem, string> _onSubmitted;

    public ShiftChangeRequestViewModel(
        IWorkScheduleService scheduleService,
        WorkShiftItem shift,
        Action<WorkShiftItem, string> onSubmitted)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        Shift = shift ?? throw new ArgumentNullException(nameof(shift));
        _onSubmitted = onSubmitted ?? throw new ArgumentNullException(nameof(onSubmitted));
    }

    public WorkShiftItem Shift { get; }
    public string DialogTitle => $"Yêu cầu đổi / hủy ca — {Shift.WorkDateDisplay}";
    public string ShiftInfoLine => $"{Shift.FullDateDisplay} · {Shift.TimeRangeDisplay} ({Shift.DurationDisplay})";
    public bool HasBookedAppointments => Shift.HasBookedAppointments;
    public string AppointmentWarningText =>
        $"Ca này hiện có {Shift.BookedAppointmentsCount} lịch hẹn đã đặt. Theo quy tắc SCH-07, Admin sẽ cần điều phối/chuyển các lịch hẹn trước khi phê duyệt hủy ca.";

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private string _reasonError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsSaving)
        {
            return;
        }

        ReasonError = string.Empty;
        FormError = string.Empty;

        if (string.IsNullOrWhiteSpace(Reason))
        {
            ReasonError = "Vui lòng nhập lý do xin đổi hoặc hủy ca trực.";
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _scheduleService.RequestShiftChangeAsync(new ShiftChangeRequest(
                ShiftId: Shift.ShiftId,
                Reason: Reason.Trim()));

            if (!result.Succeeded || result.Data is null)
            {
                FormError = result.Message;
                return;
            }

            _onSubmitted(result.Data, result.Message);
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
}
