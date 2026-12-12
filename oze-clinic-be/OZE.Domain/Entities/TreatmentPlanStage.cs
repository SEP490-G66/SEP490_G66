namespace OZE.Domain.Entities
{
    public class TreatmentPlanStage
    {
        public long Id { get; set; }
        public long TreatmentPlanId { get; set; }
        public int StageNumber { get; set; }
        public string? StageName { get; set; }
        public string? Description { get; set; }
        public int? ServiceId { get; set; }
        // The service type (loại dịch vụ) the session belongs to; null = the service itself
        public int? ServiceVariantId { get; set; }
        // How many units of the type (teeth, jaws...) the service line covers; 1 when the type has no unit
        public int Quantity { get; set; } = 1;
        public decimal EstimatedCost { get; set; }
        public decimal? ActualCost { get; set; }
        public string StageStatus { get; set; } = "Scheduled";
        public DateOnly? ScheduledDate { get; set; }
        // How long the doctor needs for this session (minutes); the booking holds it rounded up to whole slots.
        // Null: the service's EstimatedMinutes is used as a hint, or one slot.
        public int? DurationMinutes { get; set; }
        public DateOnly? ActualDate { get; set; }
        public int? PerformedByDoctorId { get; set; }
        // The doctor who is to do this session (chosen when the plan is made: the planning doctor by default, or a doctor
        // who can do the service). The front desk books the session with this doctor. PerformedByDoctorId is who really did it.
        public int? AssignedDoctorId { get; set; }
        // The visit in which the doctor did this session, so the cashier does not collect it twice with that visit
        public long? AppointmentId { get; set; }
        // The doctor's note on the session (what to watch for next time)
        public string? Notes { get; set; }
        // "Kết quả điều trị": the clinical result of the session and the patient's condition after it
        public string? Result { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual TreatmentPlan TreatmentPlan { get; set; } = null!;
        public virtual Service? Service { get; set; }
        public virtual ServiceVariant? ServiceVariant { get; set; }
        public virtual StaffProfile? PerformedByDoctor { get; set; }
        public virtual StaffProfile? AssignedDoctor { get; set; }
        public virtual Appointment? Appointment { get; set; }
        // What was done in the session, in the order the doctor listed it
        public virtual ICollection<TreatmentStageProcedure> Procedures { get; set; } = new List<TreatmentStageProcedure>();
    }
}
