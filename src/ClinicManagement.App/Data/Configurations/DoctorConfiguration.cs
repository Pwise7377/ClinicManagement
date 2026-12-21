using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> builder)
    {
        builder.ToTable("Doctor");

        builder.HasKey(x => x.DoctorId);

        builder.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(15).IsUnicode(false).IsRequired();

        builder.Property(x => x.BaseSalary).HasPrecision(18, 0);
        builder.Property(x => x.RevenueShareRate).HasPrecision(5, 2);

        // FK
        builder.HasOne(x => x.Account)
            .WithOne(a => a.Doctor)
            .HasForeignKey<Doctor>(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        // Một tài khoản chỉ gắn cho một bác sĩ (AccountId null = chưa gắn; SQL Server dùng filtered index IS NOT NULL)
        builder.HasIndex(x => x.AccountId).IsUnique();

        builder.HasOne(x => x.Specialty)
            .WithMany(s => s.Doctors)
            .HasForeignKey(x => x.SpecialtyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


