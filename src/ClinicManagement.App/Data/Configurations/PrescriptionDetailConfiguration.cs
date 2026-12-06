using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class PrescriptionDetailConfiguration : IEntityTypeConfiguration<PrescriptionDetail>
{
    public void Configure(EntityTypeBuilder<PrescriptionDetail> builder)
    {
        builder.ToTable("PrescriptionDetail");

        builder.HasKey(x => x.DetailId);

        builder.Property(x => x.UnitPrice).HasPrecision(18, 0).IsRequired();
        builder.Property(x => x.Dosage).HasMaxLength(200).IsRequired();

        // FK 
        // Relationship PrescriptionDetail n-1 Prescription
        builder.HasOne(x => x.Prescription).WithMany(p => p.PrescriptionDetails).HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Restrict);

        // Relationship PrescriptionDetail n-1 Medicine
        builder.HasOne(x => x.Medicine).WithMany(m => m.PrescriptionDetails).HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Restrict);
    }
}