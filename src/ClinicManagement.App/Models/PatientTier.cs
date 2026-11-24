namespace ClinicManagement.App.Models;

public class PatientTier
{
    public int TierId { get; set; }
    public string TierName { get; set; }
    public decimal DiscountPercent { get; set; }
}