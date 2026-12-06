using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class InsuranceCardConfiguration : IEntityTypeConfiguration<InsuranceCard>
{
    public void Configure(EntityTypeBuilder<InsuranceCard> builder)
    {
        builder.ToTable("InsuranceCard");

        builder.HasKey(x => x.CardId);

        builder.Property(x => x.CardNumber).HasMaxLength(15).IsUnicode(false).IsRequired();
        builder.HasIndex(x => x.CardNumber).IsUnique();

        // FK
        
        // Relationship: InsuranceCard n-1 Patient
        builder.HasOne(x => x.Patient)
            .WithMany(c => c.InsuranceCards)
            .HasForeignKey(x => x.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        // Relationship: InsuranceCard n-1 InsuranceLevel
        builder.HasOne(x => x.InsuranceLevel)
            .WithMany(c => c.InsuranceCards)
            .HasForeignKey(x => x.LevelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}