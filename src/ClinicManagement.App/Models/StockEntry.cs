namespace ClinicManagement.App.Models
{
    public class StockEntry
    {
        public int EntryId { get; set; }

        public int MedicineId { get; set; }
        public Medicine Medicine { get; set; } = null!;

        public int Quantity { get; set; }
        public DateTime ReceivedAt { get; set; } = DateTime.Now;
        public string Note { get; set; } = string.Empty;
    }
}
