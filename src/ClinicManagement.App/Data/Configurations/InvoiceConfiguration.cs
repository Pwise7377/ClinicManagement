using ClinicManagement.App.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.App.Data.Configurations;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        // Table Name
        builder.ToTable("Invoice");

        // PK
        builder.HasKey(x => x.InvoiceId);

        // Money columns decimal(18,0)
        builder.Property(x => x.ConsultationFee).HasPrecision(18, 0);
        builder.Property(x => x.ServiceTotal).HasPrecision(18, 0);
        builder.Property(x => x.MedicineTotal).HasPrecision(18, 0);
        builder.Property(x => x.InsuranceAmount).HasPrecision(18, 0);
        builder.Property(x => x.TierDiscount).HasPrecision(18, 0);
        builder.Property(x => x.ManualDiscount).HasPrecision(18, 0);
        builder.Property(x => x.PatientPay).HasPrecision(18, 0);

        // Enum-string columns
        builder.Property(x => x.ManualDiscountReason).HasMaxLength(200);
        builder.Property(x => x.ManualDiscountStatus).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PaymentMethod).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        
        // Realationship: Invoice 1-1 Visit (VisitId là FK,UQ)
        builder.HasOne(x => x.Visit)
            .WithOne(v => v.Invoice)
            .HasForeignKey<Invoice>(x => x.VisitId)     // Quan hệ 1-1 ghi rõ phía giữ FK
            .OnDelete(DeleteBehavior.Restrict);

        // Relationship: Invoice n-1 InsuranceCard (CardId nullable)
        builder.HasOne(x => x.InsuranceCard)
            .WithMany(c => c.Invoices)
            .HasForeignKey(x => x.CardId)
            .OnDelete(DeleteBehavior.Restrict);

        // Hai FK về Account - Ghi rõ từng cặp
        builder.HasOne(x => x.CreatedByAccount)
            .WithMany(a => a.InvoicesCreated)
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DiscountApprovedByAccount)
            .WithMany(a => a.InvoicesDiscountApproved)
            .HasForeignKey(x => x.DiscountApprovedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
