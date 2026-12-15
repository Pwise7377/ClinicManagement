using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.ToTable("Patient");
        
        // PK
        builder.HasKey(x => x.PatientId);

        // Properties
        builder.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Gender).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Phone)
            .HasMaxLength(15)
            .IsUnicode(false)           // varchar - không phải nvarchar
            .IsRequired();
        builder.Property(x => x.CreatedAt)
            .HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.LastUpdatedAt);
        builder.Property(x => x.LastUpdatedBy).HasMaxLength(100);

        // FK
        builder.HasOne(x => x.PatientTier)
            .WithMany(t => t.Patients)
            .HasForeignKey(x => x.TierId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
