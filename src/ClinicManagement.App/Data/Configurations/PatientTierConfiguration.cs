using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class PatientTierConfiguration : IEntityTypeConfiguration<PatientTier>
{
    public void Configure(EntityTypeBuilder<PatientTier> builder)
    {
        builder.ToTable("PatientTier");
        builder.HasKey(x => x.TierId);
        builder.Property(x => x.Name)
            .HasMaxLength(50)
            .IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();
        builder.Property(x => x.DiscountPercent)
            .HasPrecision(5, 2);

        // Seed lookup data
        builder.HasData(
            new PatientTier { TierId = 1, Name = "Thường", DiscountPercent = 0m },
            new PatientTier { TierId = 2, Name = "VIP", DiscountPercent = 5m },
            new PatientTier { TierId = 3, Name = "VVIP", DiscountPercent = 10m }
        );
    }
}

