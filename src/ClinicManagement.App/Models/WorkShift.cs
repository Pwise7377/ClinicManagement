using System;
namespace ClinicManagement.App.Models
{
    public class WorkShift
    {
        public int ShiftId { get; set; }

        public int DoctorId { get; set; }
        public Doctor Doctor { get; set; } = null!;

        public int? AvailabilityId { get; set; }
        public DoctorAvailability? DoctorAvailability { get; set; }

        public DateOnly WorkDate {  get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        
        public int? ApprovedBy { get; set; }
        public Account? ApprovedByAccount { get; set; } 
        public string Status { get; set; } = string.Empty;
        public string ChangeRequestReason { get; set; } = string.Empty;
    }
}
