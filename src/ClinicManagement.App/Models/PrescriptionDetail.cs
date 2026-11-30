namespace ClinicManagement.App.Models
{
    public class PrescriptionDetail
    {
        public int DetailId { get; set; }

        public int PrescriptionId { get; set; }
        public Prescription Prescription { get; set; } = null!;

        public int MedicineId { get; set; }
        public Medicine Medicine { get; set; } = null!;

        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string Dosage { get; set; } = string.Empty;
    }
}
