namespace ClinicManagement.App.Models;

public class Service
{
    public int ServiceId { get; set; }
    public string Name {  get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public bool IsInsuranceCovered { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    // FK
    public ICollection<VisitService> VisitServices { get; set; } = new List<VisitService>();
}

