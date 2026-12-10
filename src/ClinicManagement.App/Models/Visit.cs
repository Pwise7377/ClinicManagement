namespace ClinicManagement.App.Models
{
    public class Visit
    {
        public int VisitId { get; set; }
        
        public int AppointmentId { get; set; }
        public Appointment Appointment { get; set; } = null!;

        public string Symptoms { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public DateOnly? FollowUpDate { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // FK
        public Prescription? Prescription { get; set; } 
        public ICollection<VisitService> VisitServices { get; set; } = new List<VisitService>();
        public Invoice? Invoice { get; set; }
    }
}
