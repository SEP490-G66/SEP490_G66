using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
    {
        public void Configure(EntityTypeBuilder<Payment> builder)
        {
            builder.ToTable("Payments", t =>
            {
                t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
                t.HasCheckConstraint("CK_Payments_PaymentMethod", "[PaymentMethod] IN ('CASH', 'BANK_TRANSFER', 'QR_TRANSFER')");
                t.HasCheckConstraint("CK_Payments_Status", "[PaymentStatus] IN ('PENDING', 'CONFIRMED', 'FAILED', 'REFUNDED', 'VOIDED')");
                t.HasCheckConstraint("CK_Payments_Purpose", "[Purpose] IN ('Deposit', 'Regular')");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Amount).HasPrecision(18, 2);
            builder.Property(x => x.PaymentMethod).HasMaxLength(20).IsRequired();
            builder.Property(x => x.TransactionReference).HasMaxLength(100);
            builder.Property(x => x.PaymentStatus).HasMaxLength(20).HasDefaultValue("PENDING");
            builder.Property(x => x.Purpose).HasMaxLength(20).HasDefaultValue("Regular").IsRequired();
            builder.Property(x => x.Notes).HasMaxLength(500);
            builder.Property(x => x.ReceiptCode).HasMaxLength(30);
            builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
            builder.Property(x => x.StatusReason).HasMaxLength(500);
            builder.Property(x => x.VoidedByUserId).HasMaxLength(450);
            builder.Property(x => x.ReportNote).HasMaxLength(500);
            builder.Property(x => x.ReportedByUserId).HasMaxLength(450);
            builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

            builder.HasOne(x => x.Invoice)
                   .WithMany(x => x.Payments)
                   .HasForeignKey(x => x.InvoiceId)
                   .HasConstraintName("FK_Payments_Invoices")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne<ApplicationUser>()
                   .WithMany()
                   .HasForeignKey(x => x.ConfirmedByUserId)
                   .HasConstraintName("FK_Payments_ConfirmedBy")
                   .OnDelete(DeleteBehavior.NoAction);

            builder.HasOne(x => x.TreatmentPlanStage)
                   .WithMany()
                   .HasForeignKey(x => x.TreatmentPlanStageId)
                   .HasConstraintName("FK_Payments_TreatmentPlanStages")
                   .OnDelete(DeleteBehavior.NoAction)
                   .IsRequired(false);
            builder.HasOne<ApplicationUser>()
                   .WithMany()
                   .HasForeignKey(x => x.CreatedByUserId)
                   .HasConstraintName("FK_Payments_CreatedBy")
                   .OnDelete(DeleteBehavior.NoAction)
                   .IsRequired(false);
            builder.HasIndex(x => x.InvoiceId).HasDatabaseName("IX_Payments_InvoiceId");
            builder.HasIndex(x => x.ReceiptCode)
                   .HasDatabaseName("IX_Payments_ReceiptCode")
                   .HasFilter("[ReceiptCode] IS NOT NULL");
            builder.HasIndex(x => x.TreatmentPlanStageId)
                   .HasDatabaseName("IX_Payments_TreatmentPlanStageId")
                   .HasFilter("[TreatmentPlanStageId] IS NOT NULL");
            builder.HasIndex(x => x.TransactionReference)
                   .HasDatabaseName("IX_Payments_TransactionReference")
                   .IsUnique()
                   .HasFilter("[TransactionReference] IS NOT NULL");
        }
    }
}
