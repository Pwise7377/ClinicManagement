using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class PrescriptionConfiguration : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> builder)
    {
        builder.ToTable("Prescription");

        builder.HasKey(x => x.PrescriptionId);

        builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // FK 
        builder.HasOne(x => x.Visit).WithOne(v => v.Prescription).HasForeignKey<Prescription>(x => x.VisitId).OnDelete(DeleteBehavior.Restrict);
    }
}