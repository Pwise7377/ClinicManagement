using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class InsuranceLevelConfiguration : IEntityTypeConfiguration<InsuranceLevel>
{
    public void Configure(EntityTypeBuilder<InsuranceLevel> builder)
    {
        // Table Name
        builder.ToTable("InsuranceLevel");

        builder.HasKey(x => x.LevelId);

        builder.Property(x => x.Name).HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();

        builder.Property(x => x.CoveragePercent).HasPrecision(5, 2);

        // Seed lookup data
        builder.HasData(
            new InsuranceLevel { LevelId = 1, Name = "Hạng A", CoveragePercent = 100m },
            new InsuranceLevel { LevelId = 2, Name = "Hạng B", CoveragePercent = 80m },
            new InsuranceLevel { LevelId = 3, Name = "Hạng C", CoveragePercent = 50m }
        );
    }
}