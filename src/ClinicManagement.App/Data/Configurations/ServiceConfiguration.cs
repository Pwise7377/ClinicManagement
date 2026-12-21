using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        // Table Name
        builder.ToTable("Service");

        builder.HasKey(x => x.ServiceId);

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(50).HasDefaultValue(string.Empty);
        builder.Property(x => x.Price).HasPrecision(18, 0);
        builder.Property(x => x.Description).HasMaxLength(500).HasDefaultValue(string.Empty);

        // Seed lookup data
        builder.HasData(
            new Service { ServiceId = 1, Name = "Xét nghiệm máu tổng quát", Category = "Xét nghiệm", Price = 150_000m, IsInsuranceCovered = true, Description = string.Empty, IsActive = true },
            new Service { ServiceId = 2, Name = "Siêu âm ổ bụng", Category = "Chẩn đoán hình ảnh", Price = 200_000m, IsInsuranceCovered = true, Description = string.Empty, IsActive = true },
            new Service { ServiceId = 3, Name = "Chụp X-quang ngực", Category = "Chẩn đoán hình ảnh", Price = 180_000m, IsInsuranceCovered = true, Description = string.Empty, IsActive = true },
            new Service { ServiceId = 4, Name = "Điện tâm đồ", Category = "Chẩn đoán hình ảnh", Price = 100_000m, IsInsuranceCovered = true, Description = string.Empty, IsActive = true },
            new Service { ServiceId = 5, Name = "Khám tai mũi họng", Category = "Khám chuyên sâu", Price = 120_000m, IsInsuranceCovered = false, Description = string.Empty, IsActive = true }
        );
    }
}