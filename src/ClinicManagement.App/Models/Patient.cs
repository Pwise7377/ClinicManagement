namespace ClinicManagement.App.Models;

public class Patient
{
    public int PatientId { get; set;  }
    public string FullName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty; // Kiểu C# vẫn là string, nhưng nhớ cấu hình IsUnicode(false).HasMaxLength(15) ở Fluent API sau này
    public string Address { get; set; } = string.Empty;
    
    public int TierId { get; set; }
    public PatientTier PatientTier { get; set; } = null!;

    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public ICollection<InsuranceCard> InsuranceCards { get; set; } = new List<InsuranceCard>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<PatientAllergy> PatientAllergies { get; set; } = new List<PatientAllergy>();
}
