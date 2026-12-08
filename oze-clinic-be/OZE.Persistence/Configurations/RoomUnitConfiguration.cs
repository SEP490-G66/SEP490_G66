using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class RoomUnitConfiguration : IEntityTypeConfiguration<RoomUnit>
    {
        public void Configure(EntityTypeBuilder<RoomUnit> builder)
        {
            builder.ToTable("RoomUnits", t =>
            {
                t.HasCheckConstraint("CK_RoomUnits_UnitKind", "[UnitKind] IN ('Chair', 'Machine')");
                t.HasCheckConstraint("CK_RoomUnits_Status", "[Status] IN ('Active', 'Maintenance', 'Inactive')");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
            builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
            builder.Property(x => x.UnitKind).HasMaxLength(20).IsRequired();
            builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("Active");
            builder.Property(x => x.Note).HasMaxLength(500);
            builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

            builder.HasOne(x => x.Room)
                   .WithMany(x => x.Units)
                   .HasForeignKey(x => x.RoomId)
                   .HasConstraintName("FK_RoomUnits_Rooms")
                   .OnDelete(DeleteBehavior.Cascade);

            builder.HasIndex(x => x.Code).HasDatabaseName("IX_RoomUnits_Code").IsUnique();
            builder.HasIndex(x => x.RoomId).HasDatabaseName("IX_RoomUnits_RoomId");
        }
    }
}
