using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class TreatmentPlanStageConfiguration : IEntityTypeConfiguration<TreatmentPlanStage>
    {
        public void Configure(EntityTypeBuilder<TreatmentPlanStage> builder)
        {
            builder.ToTable("TreatmentPlanStages", t =>
            {
                t.HasCheckConstraint("CK_TreatmentPlanStages_Status", "[StageStatus] IN ('Scheduled', 'InProgress', 'Completed', 'Cancelled')");
                t.HasCheckConstraint("CK_TreatmentPlanStages_EstimatedCost", "[EstimatedCost] >= 0");
                t.HasCheckConstraint("CK_TreatmentPlanStages_Quantity", "[Quantity] BETWEEN 1 AND 99");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.StageName).HasMaxLength(200);
            builder.Property(x => x.Result).HasMaxLength(2000);
            builder.Property(x => x.EstimatedCost).HasPrecision(18, 2).HasDefaultValue(0m);
            builder.Property(x => x.ActualCost).HasPrecision(18, 2);
            builder.Property(x => x.Quantity).HasDefaultValue(1).HasSentinel(0);
            builder.Property(x => x.StageStatus).HasMaxLength(20).HasDefaultValue("Scheduled");
            builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

            builder.HasOne(x => x.TreatmentPlan)
                   .WithMany(x => x.Stages)
                   .HasForeignKey(x => x.TreatmentPlanId)
                   .HasConstraintName("FK_TreatmentPlanStages_Plans")
                   .OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Service)
                   .WithMany()
                   .HasForeignKey(x => x.ServiceId)
                   .HasConstraintName("FK_TreatmentPlanStages_Services")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne(x => x.ServiceVariant)
                   .WithMany()
                   .HasForeignKey(x => x.ServiceVariantId)
                   .HasConstraintName("FK_TreatmentPlanStages_ServiceVariants")
                   .OnDelete(DeleteBehavior.Restrict)
                   .IsRequired(false);
            builder.HasOne(x => x.PerformedByDoctor)
                   .WithMany()
                   .HasForeignKey(x => x.PerformedByDoctorId)
                   .HasConstraintName("FK_TreatmentPlanStages_Doctors")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne(x => x.AssignedDoctor)
                   .WithMany()
                   .HasForeignKey(x => x.AssignedDoctorId)
                   .HasConstraintName("FK_TreatmentPlanStages_AssignedDoctors")
                   .OnDelete(DeleteBehavior.NoAction)
                   .IsRequired(false);

            builder.HasOne(x => x.Appointment)
                   .WithMany()
                   .HasForeignKey(x => x.AppointmentId)
                   .HasConstraintName("FK_TreatmentPlanStages_Appointments")
                   .OnDelete(DeleteBehavior.NoAction)
                   .IsRequired(false);
            builder.HasIndex(x => x.AppointmentId)
                   .HasDatabaseName("IX_TreatmentPlanStages_AppointmentId")
                   .HasFilter("[AppointmentId] IS NOT NULL");
            builder.HasIndex(x => new { x.TreatmentPlanId, x.StageNumber })
                   .HasDatabaseName("IX_TreatmentPlanStages_PlanId");
            builder.HasIndex(x => x.ScheduledDate)
                   .HasDatabaseName("IX_TreatmentPlanStages_ScheduledDate")
                   .HasFilter("[StageStatus] = 'Scheduled'");
        }
    }
}
