namespace ClinicManagement.App.Models;

public class DoctorAvailability
{
    public int AvailabilityId {  get; set; }
    public int DoctorId {  get; set; }
    public Doctor Doctor { get; set; } = null!;

    public DateOnly WorkDate {  get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // FK
    public ICollection<WorkShift> WorkShifts { get; set; } = new List<WorkShift>(); 
}
