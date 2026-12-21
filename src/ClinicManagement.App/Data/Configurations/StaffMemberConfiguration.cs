using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public void Configure(EntityTypeBuilder<StaffMember> builder)
    {
        builder.ToTable("StaffMember", t => t.HasCheckConstraint(
            "CK_StaffMember_Role",
            $"[Role] IN ('{AccountRoles.Admin}', '{AccountRoles.Receptionist}')"));

        builder.HasKey(x => x.StaffId);

        builder.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(15).IsUnicode(false).IsRequired();
        builder.Property(x => x.Role).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(200).IsRequired();

        // FK — tài khoản tùy chọn; một tài khoản chỉ gắn cho một nhân viên (filtered unique index IS NOT NULL)
        builder.HasOne(x => x.Account)
            .WithOne()
            .HasForeignKey<StaffMember>(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.AccountId).IsUnique();
    }
}
