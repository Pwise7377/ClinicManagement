namespace ClinicManagement.App.Models;

public class PatientTier
{
    public int TierId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal DiscountPercent { get; set; }

    // FK
    public ICollection<Patient> Patients { get; set; } = new List<Patient>();
}