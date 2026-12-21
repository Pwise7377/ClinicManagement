using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class MedicineConfiguration : IEntityTypeConfiguration<Medicine>
{
    public void Configure(EntityTypeBuilder<Medicine> builder)
    {
        builder.ToTable("Medicine");

        builder.HasKey(x => x.MedicineId);

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ActiveIngredient).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Price).HasPrecision(18, 0);

        // Seed lookup data
        builder.HasData(
            new Medicine { MedicineId = 1, Name = "Paracetamol 500mg", ActiveIngredient = "Paracetamol", Unit = "Viên", Price = 2_000m, StockQuantity = 1000, LowStockThreshold = 100, IsInsuranceCovered = true, IsActive = true },
            new Medicine { MedicineId = 2, Name = "Amoxicillin 500mg", ActiveIngredient = "Amoxicillin", Unit = "Viên", Price = 5_000m, StockQuantity = 500, LowStockThreshold = 50, IsInsuranceCovered = true, IsActive = true },
            new Medicine { MedicineId = 3, Name = "Omeprazole 20mg", ActiveIngredient = "Omeprazole", Unit = "Viên", Price = 8_000m, StockQuantity = 300, LowStockThreshold = 40, IsInsuranceCovered = false, IsActive = true },
            new Medicine { MedicineId = 4, Name = "Vitamin C 500mg", ActiveIngredient = "Ascorbic Acid", Unit = "Viên", Price = 1_000m, StockQuantity = 2000, LowStockThreshold = 200, IsInsuranceCovered = false, IsActive = true },
            new Medicine { MedicineId = 5, Name = "Loratadine 10mg", ActiveIngredient = "Loratadine", Unit = "Viên", Price = 3_000m, StockQuantity = 400, LowStockThreshold = 40, IsInsuranceCovered = true, IsActive = true }
        );
    }
}