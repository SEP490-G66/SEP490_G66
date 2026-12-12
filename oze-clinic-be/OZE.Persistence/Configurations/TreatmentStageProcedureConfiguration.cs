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

            // The procedures belong to their session: they go with it
            builder.HasOne(x => x.TreatmentPlanStage)
                   .WithMany(x => x.Procedures)
                   .HasForeignKey(x => x.TreatmentPlanStageId)
                   .HasConstraintName("FK_TreatmentStageProcedures_Stages")
                   .OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(x => new { x.TreatmentPlanStageId, x.SortOrder })
                   .HasDatabaseName("IX_TreatmentStageProcedures_StageId");
        }
    }
}
