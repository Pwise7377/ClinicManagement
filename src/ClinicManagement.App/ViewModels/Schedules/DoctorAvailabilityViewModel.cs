using System.Collections.ObjectModel;
using ClinicManagement.App.Services.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Schedules;

public sealed partial class DoctorAvailabilityViewModel : ObservableObject
{
    private readonly IWorkScheduleService _scheduleService;
    private readonly int _doctorId;
    private readonly Func<string, string, bool>? _confirmAction;
    private bool _isInitializing;

    public DoctorAvailabilityViewModel(
        IWorkScheduleService scheduleService,
        int doctorId,
        string doctorDisplayName,
        Func<string, string, bool>? confirmAction = null)
    {
        _scheduleService = scheduleService ?? throw new ArgumentNullException(nameof(scheduleService));
        _doctorId = doctorId;
        DoctorDisplayName = string.IsNullOrWhiteSpace(doctorDisplayName) ? "Bác sĩ" : doctorDisplayName;
        _confirmAction = confirmAction;

        TimeSlots = AssignShiftViewModel.BuildTimeSlots();
        StatusFilters =
        [
            new("Tất cả trạng thái", null),
            new("Chờ duyệt", AvailabilityStatuses.Pending),
            new("Đã duyệt", AvailabilityStatuses.Approved),
            new("Từ chối", AvailabilityStatuses.Rejected)
        ];

        _isInitializing = true;
        _selectedStatusFilter = StatusFilters[0];
        _selectedDate = DateTime.Today.AddDays(1);
        _selectedStartTime = "07:30";
        _selectedEndTime = "11:30";
        _isInitializing = false;

        Registrations = [];
    }

    public string DoctorDisplayName { get; }
    public IReadOnlyList<string> TimeSlots { get; }
    public IReadOnlyList<ScheduleFilterOption<string?>> StatusFilters { get; }
    public ObservableCollection<DoctorAvailabilityItem> Registrations { get; }

    public bool IsMockDataSource => _scheduleService.IsMockDataSource;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private DateTime? _selectedDate;

    [ObservableProperty]
    private string _selectedStartTime = "07:30";

    [ObservableProperty]
    private string _selectedEndTime = "11:30";

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    private ScheduleFilterOption<string?>? _selectedStatusFilter;

    [ObservableProperty]
    private int _pendingCount;

    [ObservableProperty]
    private int _approvedCount;

    [ObservableProperty]
    private int _rejectedCount;

    public string SummaryText => $"Hiển thị {Registrations.Count} đăng ký · Chờ duyệt: {PendingCount} · Đã duyệt: {ApprovedCount} · Từ chối: {RejectedCount}";
    public bool IsEmpty => !IsLoading && Registrations.Count == 0;

    partial void OnSelectedStatusFilterChanged(ScheduleFilterOption<string?>? value)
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
            var all = await _scheduleService.GetAvailabilitiesAsync(_doctorId, specialtyId: null, statusFilter: null);
            PendingCount = all.Count(a => a.IsPending);
            ApprovedCount = all.Count(a => a.IsApproved);
            RejectedCount = all.Count(a => a.IsRejected);

            var filterStatus = SelectedStatusFilter?.Value;
            var filtered = string.IsNullOrWhiteSpace(filterStatus)
                ? all
                : all.Where(a => string.Equals(a.Status, filterStatus, StringComparison.Ordinal)).ToList();

            Registrations.Clear();
            foreach (var item in filtered)
            {
                Registrations.Add(item);
            }

            OnPropertyChanged(nameof(SummaryText));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsMockDataSource));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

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
    private void ApplyFullDayPreset()
    {
        SelectedStartTime = "07:30";
        SelectedEndTime = "17:00";
    }

    [RelayCommand]
    private async Task SubmitRegistrationAsync()
    {
        if (IsLoading)
        {
            return;
        }

        if (!SelectedDate.HasValue)
        {
            SetStatus("Vui lòng chọn ngày muốn đăng ký lịch rảnh.", isError: true);
            return;
        }

        if (!TimeOnly.TryParse(SelectedStartTime, out var start) || !TimeOnly.TryParse(SelectedEndTime, out var end))
        {
            SetStatus("Khung giờ bắt đầu/kết thúc không hợp lệ.", isError: true);
            return;
        }

        try
        {
            var result = await _scheduleService.RegisterAvailabilityAsync(new RegisterAvailabilityRequest(
                DoctorId: _doctorId,
                WorkDate: DateOnly.FromDateTime(SelectedDate.Value),
                StartTime: start,
                EndTime: end,
                Note: Note.Trim()));

            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                Note = string.Empty;
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task CancelRegistrationAsync(DoctorAvailabilityItem? item)
    {
        if (item is null || !item.IsPending || IsLoading)
        {
            return;
        }

        if (_confirmAction is not null
            && !_confirmAction(
                "Xác nhận hủy đăng ký",
                $"Bạn muốn hủy đăng ký lịch rảnh ngày {item.WorkDateDisplay} ({item.TimeRangeDisplay})?"))
        {
            return;
        }

        try
        {
            var result = await _scheduleService.CancelAvailabilityAsync(item.AvailabilityId);
            SetStatus(result.Message, isError: !result.Succeeded);
            if (result.Succeeded)
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        IsError = isError;
        StatusMessage = message;
    }
}
