using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class DoctorAvailabilityConfiguration : IEntityTypeConfiguration<DoctorAvailability>
{
    public void Configure(EntityTypeBuilder<DoctorAvailability> builder)
    {
        builder.ToTable("DoctorAvailability", t =>
            t.HasCheckConstraint("CK_DoctorAvailability_TimeRange", "[EndTime] > [StartTime]"));

        builder.HasKey(x => x.AvailabilityId);

        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RejectReason).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // Tra cứu lịch rảnh/ca theo bác sĩ + ngày (ma trận tuần, kiểm tra chồng giờ SCH-04)
        builder.HasIndex(x => new { x.DoctorId, x.WorkDate });

        // FK
        builder.HasOne(x => x.Doctor)
            .WithMany(a => a.Availabilities)
            .HasForeignKey(x => x.DoctorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
