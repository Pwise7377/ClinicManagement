namespace ClinicManagement.App.Models
{
    public class Prescription
    {
        public int PrescriptionId { get; set; }
        
        public int VisitId { get; set; }
        public Visit Visit { get; set; } = null!;

        public DateTime CreatedAt { get; set; } = DateTime.Now; 

        // FK
        public ICollection<PrescriptionDetail> PrescriptionDetails { get; set; } = new List<PrescriptionDetail>();
    }
}
