using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.ToTable("Specialty");

        builder.HasKey(x => x.SpecialtyId);

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();

        builder.Property(x => x.ConsultationFee).HasPrecision(18, 0);
        builder.Property(x => x.LeadDoctorName).HasMaxLength(100).HasDefaultValue(string.Empty);
        builder.Property(x => x.Description).HasMaxLength(500).HasDefaultValue(string.Empty);

        // Seed lookup data
        builder.HasData(
            new Specialty { SpecialtyId = 1, Name = "Nội tổng quát", ConsultationFee = 200_000m, LeadDoctorName = string.Empty, Description = string.Empty, IsActive = true },
            new Specialty { SpecialtyId = 2, Name = "Nhi khoa", ConsultationFee = 250_000m, LeadDoctorName = string.Empty, Description = string.Empty, IsActive = true },
            new Specialty { SpecialtyId = 3, Name = "Tim mạch", ConsultationFee = 350_000m, LeadDoctorName = string.Empty, Description = string.Empty, IsActive = true },
            new Specialty { SpecialtyId = 4, Name = "Răng-Hàm-Mặt", ConsultationFee = 250_000m, LeadDoctorName = string.Empty, Description = string.Empty, IsActive = true },
            new Specialty { SpecialtyId = 5, Name = "Mắt", ConsultationFee = 250_000m, LeadDoctorName = string.Empty, Description = string.Empty, IsActive = true }
        );
    }
}
