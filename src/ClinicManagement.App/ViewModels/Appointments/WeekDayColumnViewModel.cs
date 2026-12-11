namespace ClinicManagement.App.ViewModels.Appointments;

public sealed record FreeSlotChip(DateOnly Date, TimeOnly Time, int DurationMinutes = 20)
{
    public string ChipLabel => $"{Time:HH:mm} ({DurationMinutes}p)";
    public string CardTitle => $"Ô TRỐNG {Time:HH:mm}";
    public string CardSubtitle => $"{DurationMinutes} phút sẵn sàng";
    public DateTime StartDateTime => Date.ToDateTime(Time);
}

public sealed class WeekDayColumnViewModel
{
    public WeekDayColumnViewModel(DateOnly date, int appointmentCount)
    {
        Date = date;
        IsToday = date == DateOnly.FromDateTime(DateTime.Today);
        IsSunday = date.DayOfWeek == DayOfWeek.Sunday;
        DayOfWeekLabel = date.DayOfWeek switch
        {
            DayOfWeek.Monday => "Thứ 2",
            DayOfWeek.Tuesday => "Thứ 3",
            DayOfWeek.Wednesday => "Thứ 4",
            DayOfWeek.Thursday => "Thứ 5",
            DayOfWeek.Friday => "Thứ 6",
            DayOfWeek.Saturday => "Thứ 7",
            DayOfWeek.Sunday => "Chủ Nhật",
            _ => string.Empty
        };
        DateShortLabel = IsToday ? $"{date:dd/MM} (Hôm nay)" : date.ToString("dd/MM");
        Count = appointmentCount;
    }

    public DateOnly Date { get; }
    public bool IsToday { get; }
    public bool IsSunday { get; }
    public string DayOfWeekLabel { get; }
    public string DateShortLabel { get; }
    public int Count { get; }
}

public sealed class WeekGridCellViewModel
{
    public WeekGridCellViewModel(
        DateOnly date,
        TimeOnly slotStart,
        IReadOnlyList<AppointmentItemViewModel> appointments,
        bool isTodayColumn,
        FreeSlotChip? freeSlot)
    {
        Date = date;
        SlotStart = slotStart;
        Appointments = appointments;
        IsTodayColumn = isTodayColumn;
        FreeSlot = freeSlot;
    }

    public DateOnly Date { get; }
    public TimeOnly SlotStart { get; }
    public IReadOnlyList<AppointmentItemViewModel> Appointments { get; }
    public bool IsTodayColumn { get; }
    public bool IsSundayColumn => Date.DayOfWeek == DayOfWeek.Sunday;
    public FreeSlotChip? FreeSlot { get; }
    public bool HasAppointments => Appointments.Count > 0;
    public bool ShowFreeSlot => !HasAppointments && FreeSlot is not null;
}

public sealed class WeekTimeRowViewModel
{
    public WeekTimeRowViewModel(
        string timeLabel,
        string durationLabel,
        bool isLunchBreak,
        string breakCaption,
        IReadOnlyList<WeekGridCellViewModel> cells)
    {
        TimeLabel = timeLabel;
        DurationLabel = durationLabel;
        IsLunchBreak = isLunchBreak;
        BreakCaption = breakCaption;
        Cells = cells;
    }

    public string TimeLabel { get; }
    public string DurationLabel { get; }
    public bool IsLunchBreak { get; }
    public bool IsSlotRow => !IsLunchBreak;
    public string BreakCaption { get; }
    public IReadOnlyList<WeekGridCellViewModel> Cells { get; }
}
