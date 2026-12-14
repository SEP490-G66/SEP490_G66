using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class MinorSurgeryProcedureConfiguration : IEntityTypeConfiguration<MinorSurgeryProcedure>
    {
        public void Configure(EntityTypeBuilder<MinorSurgeryProcedure> builder)
        {
            builder.ToTable("MinorSurgeryProcedures", t =>
            {
                t.HasCheckConstraint("CK_MinorSurgeryProcedures_UnitPrice", "[UnitPrice] >= 0");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Name).HasMaxLength(300).IsRequired();
            builder.Property(x => x.Description).HasMaxLength(500);
            builder.Property(x => x.UnitPrice).HasColumnType("decimal(18,2)").HasDefaultValue(0m);
            builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

            // The procedures belong to the minor surgery turn: they go with it (and with the visit, through it)
            builder.HasOne(x => x.QueueEntry)
                   .WithMany()
                   .HasForeignKey(x => x.QueueEntryId)
                   .HasConstraintName("FK_MinorSurgeryProcedures_QueueEntries")
                   .OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Appointment)
                   .WithMany()
                   .HasForeignKey(x => x.AppointmentId)
                   .HasConstraintName("FK_MinorSurgeryProcedures_Appointments")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne(x => x.StaffProfile)
                   .WithMany()
                   .HasForeignKey(x => x.StaffProfileId)
                   .HasConstraintName("FK_MinorSurgeryProcedures_StaffProfiles")
                   .OnDelete(DeleteBehavior.NoAction);

            builder.HasIndex(x => new { x.QueueEntryId, x.SortOrder })
                   .HasDatabaseName("IX_MinorSurgeryProcedures_QueueEntryId");
            builder.HasIndex(x => x.AppointmentId)
                   .HasDatabaseName("IX_MinorSurgeryProcedures_AppointmentId");
        }
    }
}
