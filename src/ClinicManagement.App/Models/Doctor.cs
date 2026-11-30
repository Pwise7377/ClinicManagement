namespace ClinicManagement.App.Models;

public class Doctor
{
    public int DoctorId {  get; set; }
    
    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;

    public int SpecialtyId { get; set; }
    public Specialty Specialty { get; set; } = null!;

    public decimal BaseSalary { get; set; }
    public decimal RevenueShareRate { get; set; }

    public ICollection<DoctorAvailability> Availabilities { get; set; } = new List<DoctorAvailability>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<WorkShift> WorkShifts { get; set; } = new List<WorkShift>();
}