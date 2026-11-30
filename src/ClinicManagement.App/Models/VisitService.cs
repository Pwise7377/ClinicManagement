namespace ClinicManagement.App.Models
{
    public class VisitService
    {
        public int VisitServiceId { get; set; }

        public int VisitId { get; set; }
        public Visit Visit { get; set; } = null!;

        public int ServiceId { get; set; }
        public Service Service { get; set; } = null!;

        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
    }
}
