namespace ClinicManagement.App.Models
{
    public class Invoice
    {
        public int InvoiceId { get; set; }

        public int VisitId { get; set; }
        public Visit Visit { get; set; } = null!;

        public int? CardId { get; set; }
        public InsuranceCard? InsuranceCard { get; set; }

        public decimal ConsultationFee { get; set; }
        public decimal ServiceTotal { get; set; }
        public decimal MedicineTotal { get; set; }
        public decimal InsuranceAmount { get; set; }
        public decimal TierDiscount { get; set; }
        public decimal ManualDiscount { get; set; }
        public string ManualDiscountReason { get; set; } = string.Empty;
        public string ManualDiscountStatus { get; set; } = "None";

        public int? DiscountApprovedBy { get; set; }
        public Account? DiscountApprovedByAccount { get; set; }
        public int CreatedBy { get; set; }
        public Account CreatedByAccount { get; set; } = null!;

        public decimal PatientPay { get; set; }
        public string Status { get; set; } = "Unpaid";
        public string PaymentMethod { get; set; } = string.Empty;
        public DateTime? PaidAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
