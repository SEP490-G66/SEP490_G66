using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class TreatmentStageProcedureConfiguration : IEntityTypeConfiguration<TreatmentStageProcedure>
    {
        public void Configure(EntityTypeBuilder<TreatmentStageProcedure> builder)
        {
            builder.ToTable("TreatmentStageProcedures", t =>
            {
                t.HasCheckConstraint("CK_TreatmentStageProcedures_Quantity", "[Quantity] >= 1");
                t.HasCheckConstraint("CK_TreatmentStageProcedures_UnitPrice", "[UnitPrice] >= 0");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Name).HasMaxLength(300).IsRequired();
            builder.Property(x => x.Unit).HasMaxLength(20).IsRequired();
            builder.Property(x => x.Description).HasMaxLength(500);
            builder.Property(x => x.UnitPrice).HasColumnType("decimal(18,2)").HasDefaultValue(0m);
            builder.Property(x => x.PriceNote).HasMaxLength(500);

            // The procedures belong to their session: they go with it
            builder.HasOne(x => x.TreatmentPlanStage)
                   .WithMany(x => x.Procedures)
                   .HasForeignKey(x => x.TreatmentPlanStageId)
                   .HasConstraintName("FK_TreatmentStageProcedures_Stages")
                   .OnDelete(DeleteBehavior.Cascade);
            // The service and type picked: kept while a procedure refers to them
            builder.HasOne<Service>()
                   .WithMany()
                   .HasForeignKey(x => x.ServiceId)
                   .HasConstraintName("FK_TreatmentStageProcedures_Services")
                   .OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<ServiceVariant>()
                   .WithMany()
                   .HasForeignKey(x => x.ServiceVariantId)
                   .HasConstraintName("FK_TreatmentStageProcedures_ServiceVariants")
                   .OnDelete(DeleteBehavior.Restrict);
            builder.HasIndex(x => new { x.TreatmentPlanStageId, x.SortOrder })
                   .HasDatabaseName("IX_TreatmentStageProcedures_StageId");
        }
    }
}
