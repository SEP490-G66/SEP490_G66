namespace OZE.Common.Models
{
    public class TreatmentPlanStageResponse
    {
        public long Id { get; set; }
        public int StageNumber { get; set; }
        public int? DurationMinutes { get; set; }
        public string? StageName { get; set; }
        public string? Description { get; set; }
        public int? ServiceId { get; set; }
        public string? ServiceName { get; set; }
        // The service type (loại dịch vụ) and how many of its unit; null type = the service itself
        public int? ServiceVariantId { get; set; }
        public int Quantity { get; set; } = 1;
        public decimal EstimatedCost { get; set; }
        public decimal? ActualCost { get; set; }
        public string StageStatus { get; set; } = string.Empty;
        public DateOnly? ScheduledDate { get; set; }
        public DateOnly? ActualDate { get; set; }
        public int? PerformedByDoctorId { get; set; }
        // The doctor who is to do the session (the planning doctor for sessions saved before this was chosen)
        public int? AssignedDoctorId { get; set; }
        public string? AssignedDoctorName { get; set; }
        public string? Notes { get; set; }
        public string? Result { get; set; }
        public List<TreatmentProcedureResponse> Procedures { get; set; } = new();
        public DateTimeOffset? CompletedAt { get; set; }

        // The appointment booked for the session, if any
        public long? AppointmentId { get; set; }

        // On an invoice already (paid or billed): kept as it is when the plan is changed
        public bool Invoiced { get; set; }

        // Payment of the session, for the doctor to follow: null = not on an invoice yet, "Paid", or "Owing" with AmountDue
        public string? PaymentStatus { get; set; }
        public decimal? AmountDue { get; set; }
        public decimal? AmountPaid { get; set; }
    }
}
