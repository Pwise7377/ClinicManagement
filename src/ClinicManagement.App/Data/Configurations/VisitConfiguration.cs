using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class VisitConfiguration : IEntityTypeConfiguration<Visit>
{
    public void Configure(EntityTypeBuilder<Visit> builder)
    {
        builder.ToTable("Visit");

        builder.HasKey(x => x.VisitId);

        // nvarchar(max) - Fluent tự set
        builder.Property(x => x.Symptoms).IsRequired();
        builder.Property(x => x.Diagnosis).IsRequired();
        builder.Property(x => x.Note).IsRequired();

        builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // FK Relationship Visit 1-1 Appointment
        builder.HasOne(x => x.Appointment)
            .WithOne(a => a.Visit)
            .HasForeignKey<Visit>(x => x.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}