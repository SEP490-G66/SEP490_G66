using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.Persistence.Configurations
{
    public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
    {
        public void Configure(EntityTypeBuilder<Appointment> builder)
        {
            builder.ToTable("Appointments", t =>
            {
                t.HasCheckConstraint("CK_Appointments_Type", "[AppointmentType] IN ('BOOKED', 'WALK_IN')");
                t.HasCheckConstraint("CK_Appointments_Status", "[Status] IN ('PENDING', 'CONFIRMED', 'CHECKED_IN', 'IN_SERVICE', 'COMPLETED', 'CANCELLED', 'NO_SHOW')");
                t.HasCheckConstraint("CK_Appointments_Priority", "[Priority] IN (0, 1, 2)");
            });
            builder.HasKey(x => x.Id);

            builder.Property(x => x.AppointmentType).HasMaxLength(10).IsRequired();
            builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("PENDING");
            builder.Property(x => x.Priority).HasDefaultValue(0);
            builder.Property(x => x.PriorityReason).HasMaxLength(500);
            builder.Property(x => x.CancellationReason).HasMaxLength(500);
            builder.Property(x => x.RowVersion).IsRowVersion();
            builder.Property(x => x.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

            builder.HasOne(x => x.Patient)
                   .WithMany(x => x.Appointments)
                   .HasForeignKey(x => x.PatientId)
                   .HasConstraintName("FK_Appointments_Patients")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne(x => x.Doctor)
                   .WithMany()
                   .HasForeignKey(x => x.DoctorId)
                   .HasConstraintName("FK_Appointments_Doctors")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne<ApplicationUser>()
                   .WithMany()
                   .HasForeignKey(x => x.CancelledByUserId)
                   .HasConstraintName("FK_Appointments_CancelledBy")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne<ApplicationUser>()
                   .WithMany()
                   .HasForeignKey(x => x.CreatedByUserId)
                   .HasConstraintName("FK_Appointments_CreatedBy")
                   .OnDelete(DeleteBehavior.NoAction);
            builder.HasOne(x => x.ParentAppointment)
                   .WithMany()
                   .HasForeignKey(x => x.ParentAppointmentId)
                   .HasConstraintName("FK_Appointments_ParentAppointment")
                   .OnDelete(DeleteBehavior.NoAction);
            // Separate from TreatmentPlanStage.AppointmentId (the visit the session was done in, set on completion)
            builder.HasOne(x => x.TreatmentPlanStage)
                   .WithMany()
                   .HasForeignKey(x => x.TreatmentPlanStageId)
                   .HasConstraintName("FK_Appointments_TreatmentPlanStages")
                   .OnDelete(DeleteBehavior.NoAction);

            builder.HasIndex(x => new { x.PatientId, x.AppointmentDate })
                   .HasDatabaseName("IX_Appointments_PatientId_Date")
                   .IncludeProperties(x => new { x.Status, x.AppointmentType });
            builder.HasIndex(x => new { x.DoctorId, x.AppointmentDate })
                   .HasDatabaseName("IX_Appointments_DoctorId_Date")
                   // Filtered indexes do not support NOT IN.
                   .HasFilter("[Status] <> 'CANCELLED' AND [Status] <> 'NO_SHOW'");
            builder.HasIndex(x => new { x.Status, x.AppointmentDate })
                   .HasDatabaseName("IX_Appointments_Status_Date")
                   .HasFilter("[Status] IN ('PENDING', 'CONFIRMED')");
            builder.HasIndex(x => x.ParentAppointmentId)
                   .HasDatabaseName("IX_Appointments_ParentAppointmentId");
            builder.Property(x => x.ChargeExamFee).HasDefaultValue(false);
            // Last guard against a double booking: one doctor cannot hold two bookings starting at the same time
            // (only the bookings that still hold their slot; past days and walk-ins keep their own history)
            builder.HasIndex(x => new { x.DoctorId, x.AppointmentDate, x.TimeSlotStart })
                   .IsUnique()
                   .HasDatabaseName(AppointmentConstants.DoctorSlotIndex)
                   .HasFilter("[Status] IN ('PENDING', 'CONFIRMED') AND [DoctorId] IS NOT NULL AND [TimeSlotStart] IS NOT NULL");
            builder.Property(x => x.IdempotencyKey).HasMaxLength(AppointmentConstants.IdempotencyKeyMaxLength);
            // The same booking request sent twice (a double click, a retry) is saved once
            builder.HasIndex(x => x.IdempotencyKey)
                   .IsUnique()
                   .HasDatabaseName(AppointmentConstants.IdempotencyKeyIndex)
                   .HasFilter("[IdempotencyKey] IS NOT NULL");
            builder.HasIndex(x => x.TreatmentPlanStageId)
                   .HasDatabaseName("IX_Appointments_TreatmentPlanStageId")
                   .HasFilter("[TreatmentPlanStageId] IS NOT NULL");
        }
    }
}
