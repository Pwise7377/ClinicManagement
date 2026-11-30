namespace ClinicManagement.App.Models
{
    public class InsuranceCard
    {
        public int CardId { get; set; }
        public int PatientId { get; set; }
        public Patient Patient { get; set; } = null!;

        public string CardNumber { get; set; } = string.Empty;

        public int LevelId { get; set; }
        public InsuranceLevel InsuranceLevel { get; set; } = null!;

        public DateOnly ExpiryDate { get; set; }

        // FK
        public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
    }
}
