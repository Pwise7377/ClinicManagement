using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class PatientAllergyConfiguration : IEntityTypeConfiguration<PatientAllergy>
{
    public void Configure(EntityTypeBuilder<PatientAllergy> builder)
    {
        builder.ToTable("PatientAllergy");

        builder.HasKey(x => x.AllergyId);

        builder.Property(x => x.ActiveIngredient).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(200).IsRequired();

        // FK
        builder.HasOne(x => x.Patient)
            .WithMany(a => a.PatientAllergies)
            .HasForeignKey(x => x.PatientId)
            .OnDelete(DeleteBehavior.Restrict); 
    }
}

