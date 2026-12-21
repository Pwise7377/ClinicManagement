namespace ClinicManagement.App.Models;

public class Specialty
{
    public int SpecialtyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal ConsultationFee { get; set; }
    public string LeadDoctorName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>();
}