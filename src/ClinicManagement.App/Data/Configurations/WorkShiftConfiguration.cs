using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class WorkShiftConfiguration : IEntityTypeConfiguration<WorkShift>
{
    public void Configure(EntityTypeBuilder<WorkShift> builder)
    {
        builder.ToTable("WorkShift", t =>
            t.HasCheckConstraint("CK_WorkShift_TimeRange", "[EndTime] > [StartTime]"));

        builder.HasKey(x => x.ShiftId);

        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ChangeRequestReason).HasMaxLength(200).IsRequired();

        // Tra cứu ca theo bác sĩ + ngày (ma trận tuần, kiểm tra chồng giờ SCH-04, đếm lịch hẹn trong ca)
        builder.HasIndex(x => new { x.DoctorId, x.WorkDate });

        // 3 FK
        // Relationship WorkShift n-1 Doctor
        builder.HasOne(x => x.Doctor).WithMany(d => d.WorkShifts).HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);

        // Relationship WorkShift n-1 DoctorAvailability - AvailabilityId nullable (int?). EF tự biết nullable → cột NULL, không cần IsRequired(false)
        builder.HasOne(x => x.DoctorAvailability).WithMany(a => a.WorkShifts).HasForeignKey(x => x.AvailabilityId).OnDelete(DeleteBehavior.Restrict);

        // Relationship Workshift n-1 Account
        builder.HasOne(x => x.ApprovedByAccount).WithMany(a => a.WorkShiftsApproved).HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
