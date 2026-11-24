namespace ClinicManagement.App.Models;

public class Medicine
{
    public int MedicineId { get; set; }
    public string Name { get; set; }
    public string ActiveIngredient { get; set;  }
    public string Unit { get; set; }
    public decimal Price { get; set;  }
    public int StockQuantity { get; set;  }
    public bool IsInsuranceCovered { get; set; }
    public bool IsActive { get; set; }
}
