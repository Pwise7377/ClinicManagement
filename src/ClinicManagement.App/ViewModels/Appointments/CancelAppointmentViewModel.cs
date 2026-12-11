using System.Collections;
using System.ComponentModel;
using ClinicManagement.App.Services.Appointments;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Appointments;

public partial class CancelAppointmentViewModel : ObservableObject, INotifyDataErrorInfo
{
    private const int MaxReasonLength = 200;
    private const string OtherReasonOption = "Lý do khác (nhập chi tiết bên dưới)";

    private readonly IAppointmentService _appointmentService;
    private readonly AppointmentListItem _existing;
    private readonly Action<string>? _onCancelled;
    private string _reasonError = string.Empty;

    public CancelAppointmentViewModel(
        IAppointmentService appointmentService,
        AppointmentListItem existing,
        string recordedByDisplay,
        Action<string>? onCancelled = null)
    {
        _appointmentService = appointmentService ?? throw new ArgumentNullException(nameof(appointmentService));
        _existing = existing ?? throw new ArgumentNullException(nameof(existing));
        RecordedByDisplay = string.IsNullOrWhiteSpace(recordedByDisplay) ? "Nhân viên tiếp đón" : recordedByDisplay;
        _onCancelled = onCancelled;

        ReasonCategories =
        [
            "Bệnh nhân bận đột xuất (Gia đình / Công tác)",
            "Bệnh nhân yêu cầu dời sang ngày khác",
            "Không liên hệ được bệnh nhân xác nhận",
            "Bác sĩ thay đổi lịch làm việc đột xuất",
            OtherReasonOption
        ];
        _selectedReasonCategory = ReasonCategories[0];
    }

    public string AppointmentCode => _existing.AppointmentCode;
    public string PatientCode => _existing.PatientCode;
    public string PatientName => _existing.PatientName;
    public string PatientAgeGender => $"({_existing.PatientAge} tuổi - {_existing.PatientGender})";
    public string PatientPhone => _existing.PatientPhone;
    public string PatientTierName => _existing.PatientTierName;
    public bool IsVipPatient => _existing.PatientTierDiscountPercent > 0;
    public string SpecialtyName => _existing.SpecialtyName;
    public string DoctorName => _existing.DoctorName;
    public string AppointmentReason => _existing.Reason;
    public string SlotTimeText => _existing.StartTime.ToString("HH:mm");
    public string SlotDateText => _existing.StartTime.ToString("dd/MM/yyyy");
    public string AppointmentTimeSummary =>
        $"{_existing.StartTime:HH:mm} - {GetVietnameseDayOfWeek(_existing.StartTime.DayOfWeek)}, {_existing.StartTime:dd/MM/yyyy}";
    public string RecordedByDisplay { get; }
    public IReadOnlyList<string> ReasonCategories { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharacterCountDisplay))]
    private string _selectedReasonCategory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharacterCountDisplay))]
    private string _cancelReasonDetail = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isBusy;

    public string CharacterCountDisplay => $"{(CancelReasonDetail?.Length ?? 0)} / {MaxReasonLength} ký tự";

    public string ReasonError
    {
        get => _reasonError;
        private set
        {
            if (SetProperty(ref _reasonError, value))
            {
                OnPropertyChanged(nameof(HasErrors));
                ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(CancelReasonDetail)));
            }
        }
    }

    public bool HasErrors => ReasonError.Length > 0;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) =>
        (string.IsNullOrEmpty(propertyName) || propertyName == nameof(CancelReasonDetail)) && ReasonError.Length > 0
            ? new[] { ReasonError }
            : Array.Empty<string>();

    partial void OnSelectedReasonCategoryChanged(string value)
    {
        ReasonError = string.Empty;
        FormError = string.Empty;
    }

    partial void OnCancelReasonDetailChanged(string value)
    {
        ReasonError = string.Empty;
        FormError = string.Empty;
    }

    private bool CanSubmit() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        FormError = string.Empty;
        var detail = CancelReasonDetail?.Trim() ?? string.Empty;
        var category = SelectedReasonCategory?.Trim() ?? string.Empty;

        string finalReason;
        if (string.Equals(category, OtherReasonOption, StringComparison.Ordinal))
        {
            if (detail.Length == 0)
            {
                ReasonError = "Vui lòng nhập chi tiết lý do hủy lịch hẹn (bắt buộc theo BR-12).";
                return;
            }

            finalReason = detail;
        }
        else
        {
            if (category.Length == 0)
            {
                ReasonError = "Vui lòng chọn lý do hủy lịch hẹn.";
                return;
            }

            finalReason = detail.Length > 0 ? $"{category}: {detail}" : category;
        }

        if (finalReason.Length > MaxReasonLength)
        {
            finalReason = finalReason[..MaxReasonLength];
        }

        IsBusy = true;
        try
        {
            var result = await _appointmentService.CancelAsync(
                new CancelAppointmentRequest(_existing.AppointmentId, finalReason));

            if (result.Succeeded)
            {
                _onCancelled?.Invoke(result.Message);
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
