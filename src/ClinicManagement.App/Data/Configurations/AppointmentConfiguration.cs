using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("Appointment");

        builder.HasKey(x => x.AppointmentId);

        builder.Property(x => x.Reason).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CancelReason).HasMaxLength(200); 
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // FK
        builder.HasOne(x => x.Patient).WithMany(a => a.Appointments).HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Doctor).WithMany(a => a.Appointments).HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
    }
}