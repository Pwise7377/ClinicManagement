namespace ClinicManagement.App.Models;

public class Doctor
{
    public int DoctorId {  get; set; }
    
    // Hồ sơ nhân sự: tài khoản đăng nhập chỉ là tùy chọn (AccountId null = chưa gắn tài khoản)
    public int? AccountId { get; set; }
    public Account? Account { get; set; }

    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public int SpecialtyId { get; set; }
    public Specialty Specialty { get; set; } = null!;

    public decimal BaseSalary { get; set; }
    public decimal RevenueShareRate { get; set; }

    public ICollection<DoctorAvailability> Availabilities { get; set; } = new List<DoctorAvailability>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<WorkShift> WorkShifts { get; set; } = new List<WorkShift>();
}