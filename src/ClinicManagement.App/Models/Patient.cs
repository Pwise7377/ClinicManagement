namespace ClinicManagement.App.Models;

public class Patient
{
    public int PatientId { get; set;  }
    public string FullName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public string Gender { get; set;  }
    public string Phone { get; set; }
    public string Address { get; set; }
    
    public int TierId { get; set; }
    public PatientTier PatientTier { get; set; } = null!;

    public bool IsDeleted { get; set; }
    public DateTime CreateAt { get; set; } = DateTime.Now;
}
