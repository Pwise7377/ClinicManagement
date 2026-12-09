using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class StockEntryConfiguration : IEntityTypeConfiguration<StockEntry>
{
    public void Configure(EntityTypeBuilder<StockEntry> builder)
    {
        builder.ToTable("StockEntry");

        builder.HasKey(x => x.EntryId);

        // builder.Property(x => x.Quantity).IsRequired(); Khong fluent cho int (?) 
        builder.Property(x => x.ReceivedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // FK
        builder.HasOne(x => x.Medicine).WithMany(s => s.StockEntries).HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Restrict);
    }
}
