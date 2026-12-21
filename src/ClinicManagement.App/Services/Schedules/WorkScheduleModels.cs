namespace ClinicManagement.App.Services.Schedules;

public static class WorkShiftStatuses
{
    public const string Pending = "Chờ duyệt";
    public const string Approved = "Đã duyệt";
    public const string Rejected = "Từ chối";
    public const string ChangeRequested = "Yêu cầu đổi/hủy";

    // Ca "còn hiệu lực" (BR-16): đã được Admin duyệt và chưa bị hủy. Ca đang chờ xử lý yêu cầu đổi/hủy vẫn còn hiệu lực
    // cho tới khi Admin duyệt hủy (SCH-07). Dùng chung cho ma trận lịch, kiểm tra BR-02 khi đặt lịch hẹn...
    public static IReadOnlyList<string> EffectiveStatuses { get; } = [Approved, ChangeRequested];

    public static bool IsEffective(string? status) =>
        string.Equals(status, Approved, StringComparison.Ordinal)
        || string.Equals(status, ChangeRequested, StringComparison.Ordinal);
}

public static class AvailabilityStatuses
{
    public const string Pending = "Chờ duyệt";
    public const string Approved = "Đã duyệt";
    public const string Rejected = "Từ chối";
}

public sealed record ScheduleSpecialtyOption(
    int SpecialtyId,
    string Name);

public sealed record ScheduleDoctorOption(
    int DoctorId,
    string Code,
    string FullName,
    int SpecialtyId,
    string SpecialtyName)
{
    public string DisplayLabel => $"{FullName} ({SpecialtyName})";
}

public sealed record WorkShiftItem(
    int ShiftId,
    int DoctorId,
    string DoctorCode,
    string DoctorName,
    int SpecialtyId,
    string SpecialtyName,
    int? AvailabilityId,
    DateOnly WorkDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Status,
    string ApprovedByName,
    int BookedAppointmentsCount,
    int TotalSlotCapacity,
    string ChangeRequestReason)
{
    public string TimeRangeDisplay => $"{StartTime:HH\\:mm} - {EndTime:HH\\:mm}";
    public string WorkDateDisplay => WorkDate.ToString("dd/MM/yyyy");
    public string DayOfWeekVi => WorkDate.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ 2",
        DayOfWeek.Tuesday => "Thứ 3",
        DayOfWeek.Wednesday => "Thứ 4",
        DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6",
        DayOfWeek.Saturday => "Thứ 7",
        _ => "Chủ nhật"
    };

    public string FullDateDisplay => $"{DayOfWeekVi}, {WorkDate:dd/MM/yyyy}";
    public double DurationHours => Math.Round((EndTime.ToTimeSpan() - StartTime.ToTimeSpan()).TotalHours, 1);
    public string DurationDisplay => $"{DurationHours:0.#} giờ";
    public string SessionLabel => StartTime.Hour < 12 && EndTime.Hour <= 13
        ? "Ca sáng"
        : StartTime.Hour >= 12
            ? "Ca chiều"
            : "Ca cả ngày";

    public int FreeSlotCount => Math.Max(0, TotalSlotCapacity - BookedAppointmentsCount);
    public bool IsFull => FreeSlotCount == 0;
    public bool IsNearlyFull => FreeSlotCount > 0 && FreeSlotCount <= 2;
    public string SlotAvailabilityKey => IsFull ? "Full" : IsNearlyFull ? "Near" : "Open";
    public string SlotAvailabilityDisplay => IsFull
        ? $"Kín lịch ({BookedAppointmentsCount}/{TotalSlotCapacity})"
        : $"Còn {FreeSlotCount} trống ({BookedAppointmentsCount}/{TotalSlotCapacity})";
    public string CompactAppointmentBadge => $"{BookedAppointmentsCount} hẹn";

    public bool IsApproved => string.Equals(Status, WorkShiftStatuses.Approved, StringComparison.Ordinal);
    public bool IsChangeRequested => string.Equals(Status, WorkShiftStatuses.ChangeRequested, StringComparison.Ordinal);
    public bool CanRequestChange => IsApproved;
    public bool HasBookedAppointments => BookedAppointmentsCount > 0;
}

public sealed record DoctorAvailabilityItem(
    int AvailabilityId,
    int DoctorId,
    string DoctorCode,
    string DoctorName,
    int SpecialtyId,
    string SpecialtyName,
    DateOnly WorkDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Status,
    string Note,
    string RejectReason,
    DateTime CreatedAt)
{
    public string WorkDateDisplay => WorkDate.ToString("dd/MM/yyyy");
    public string DayOfWeekVi => WorkDate.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ 2",
        DayOfWeek.Tuesday => "Thứ 3",
        DayOfWeek.Wednesday => "Thứ 4",
        DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6",
        DayOfWeek.Saturday => "Thứ 7",
        _ => "Chủ nhật"
    };
    public string FullDateDisplay => $"{DayOfWeekVi}, {WorkDate:dd/MM/yyyy}";
    public string TimeRangeDisplay => $"{StartTime:HH\\:mm} - {EndTime:HH\\:mm}";
    public string SessionLabel => StartTime.Hour < 12 && EndTime.Hour <= 13
        ? "Ca sáng"
        : StartTime.Hour >= 12
            ? "Ca chiều"
            : "Ca cả ngày";
    public string CreatedAtDisplay => CreatedAt.ToString("dd/MM/yyyy HH:mm");
    public bool IsPending => string.Equals(Status, AvailabilityStatuses.Pending, StringComparison.Ordinal);
    public bool IsApproved => string.Equals(Status, AvailabilityStatuses.Approved, StringComparison.Ordinal);
    public bool IsRejected => string.Equals(Status, AvailabilityStatuses.Rejected, StringComparison.Ordinal);
    public string StatusKey => IsApproved ? "Approved" : IsRejected ? "Rejected" : "Pending";
    public string NoteDisplay => string.IsNullOrWhiteSpace(RejectReason)
        ? (string.IsNullOrWhiteSpace(Note) ? "—" : Note)
        : $"{Note} (Lý do từ chối: {RejectReason})".Trim();
}

public sealed record WeekDayHeaderInfo(
    DateOnly Date,
    string DayName,
    string ShortDate,
    bool IsToday);

public sealed record DayScheduleCell(
    DateOnly Date,
    bool IsToday,
    IReadOnlyList<WorkShiftItem> Shifts,
    int PendingAvailabilityCount)
{
    public bool HasShifts => Shifts.Count > 0;
    public bool IsEmpty => Shifts.Count == 0 && PendingAvailabilityCount == 0;
    public bool HasPendingAvailability => PendingAvailabilityCount > 0;
    public string PendingBadgeText => $"+{PendingAvailabilityCount} ĐK chờ";
}

public sealed record WeeklyDoctorScheduleRow(
    int DoctorId,
    string DoctorCode,
    string DoctorName,
    int SpecialtyId,
    string SpecialtyName,
    DayScheduleCell Mon,
    DayScheduleCell Tue,
    DayScheduleCell Wed,
    DayScheduleCell Thu,
    DayScheduleCell Fri,
    DayScheduleCell Sat,
    DayScheduleCell Sun)
{
    public int TotalShiftsThisWeek =>
        Mon.Shifts.Count + Tue.Shifts.Count + Wed.Shifts.Count + Thu.Shifts.Count
        + Fri.Shifts.Count + Sat.Shifts.Count + Sun.Shifts.Count;

    public string WeeklyShiftCountDisplay => $"{TotalShiftsThisWeek} ca / tuần";
}

public sealed record WeeklyScheduleMatrix(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    IReadOnlyList<WeekDayHeaderInfo> Headers,
    IReadOnlyList<WeeklyDoctorScheduleRow> Rows,
    int TotalApprovedShifts,
    int TotalFreeSlots,
    int PendingApprovalCount)
{
    public string WeekRangeDisplay => $"{WeekStart:dd/MM/yyyy} – {WeekEnd:dd/MM/yyyy}";
}

public sealed record CreateWorkShiftRequest(
    int DoctorId,
    DateOnly WorkDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string ApprovedByName);

public sealed record RegisterAvailabilityRequest(
    int DoctorId,
    DateOnly WorkDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Note);

public sealed record ShiftChangeRequest(
    int ShiftId,
    string Reason);

public sealed record ScheduleOperationResult<T>(
    bool Succeeded,
    string Message,
    T? Data = default)
{
    public static ScheduleOperationResult<T> Success(string message, T? data = default) => new(true, message, data);
    public static ScheduleOperationResult<T> Failure(string message) => new(false, message, default);
}
