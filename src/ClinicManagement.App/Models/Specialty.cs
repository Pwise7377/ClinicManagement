using ClinicManagement.App.Models;

namespace ClicnicManagement.App.Models;

public class Specialty
{
    public int SpecialtyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal ConsultationFee { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>(); 
}