using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransaction>
    {
        public void Configure(EntityTypeBuilder<BankTransaction> builder)
        {
            builder.ToTable("BankTransactions");
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Provider).HasMaxLength(20).IsRequired();
            builder.Property(x => x.Gateway).HasMaxLength(100);
            builder.Property(x => x.AccountNumber).HasMaxLength(50);
            builder.Property(x => x.TransactionDate).HasMaxLength(30);
            builder.Property(x => x.TransferType).HasMaxLength(10).IsRequired();
            builder.Property(x => x.Amount).HasPrecision(18, 2);
            builder.Property(x => x.Content).HasMaxLength(500);
            builder.Property(x => x.ReferenceCode).HasMaxLength(100);
            builder.Property(x => x.ReceiptCode).HasMaxLength(30);
            builder.Property(x => x.Status).HasMaxLength(30).IsRequired();

            // A webhook sent twice for one transaction is handled once
            builder.HasIndex(x => new { x.Provider, x.ProviderTransactionId }).IsUnique();
            builder.HasIndex(x => x.ReceiptCode);
        }
    }
}
