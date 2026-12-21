namespace ClinicManagement.App.Models;

public class Medicine
{
    public int MedicineId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ActiveIngredient { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal Price { get; set;  }
    public int StockQuantity { get; set;  }
    public int LowStockThreshold { get; set; } = 30;
    public bool IsInsuranceCovered { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastRestockedAt { get; set; }

    // FK
    public ICollection<PrescriptionDetail> PrescriptionDetails { get; set; } = new List<PrescriptionDetail>();
    public ICollection<StockEntry> StockEntries { get; set; } = new List<StockEntry>();
}
