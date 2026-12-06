using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class VisitServiceConfiguration : IEntityTypeConfiguration<VisitService>
{
    public void Configure(EntityTypeBuilder<VisitService> builder)
    {
        builder.ToTable("VisitService");

        builder.HasKey(x => x.VisitServiceId);

        builder.Property(x => x.UnitPrice).HasPrecision(18, 0).IsRequired();

        // FK
        // Relationship VisitService n-1 Visit
        builder.HasOne(x => x.Visit).WithMany(v => v.VisitServices).HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.Restrict);

        // Relationship VisitService n-1 Service
        builder.HasOne(x => x.Service).WithMany(s => s.VisitServices).HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
    }
}