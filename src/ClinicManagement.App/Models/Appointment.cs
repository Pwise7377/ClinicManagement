namespace ClinicManagement.App.Models
{
    public class Appointment
    {
        public int AppointmentId { get; set; }
        public int PatientId { get; set; }
        public Patient Patient { get; set; } = null!;

        public int DoctorId { get; set; }
        public Doctor Doctor { get; set; } = null!;

        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? CancelReason { get; set; } 
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // FK - 
        public Visit? Visit { get; set; }
    }
}
