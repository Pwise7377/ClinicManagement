namespace ClinicManagement.App.Models
{
    public class InsuranceLevel
    {
        public int LevelId { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal CoveragePercent { get; set; }

        public ICollection<InsuranceCard> InsuranceCards { get; set; } = new List<InsuranceCard>();
    }
}
