namespace ClinicManagement.App.ViewModels.Appointments;

public sealed record TimeSlotOption(TimeOnly Time)
{
    public string DisplayName => Time.ToString("HH:mm");
}

public sealed record DurationOption(int Minutes, string DisplayName);
