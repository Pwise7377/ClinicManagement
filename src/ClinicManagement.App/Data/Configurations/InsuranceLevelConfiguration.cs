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
    }
}