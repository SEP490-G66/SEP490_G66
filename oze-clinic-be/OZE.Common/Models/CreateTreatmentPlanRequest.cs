using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // A draft plan made by the doctor during an examination; stages are numbered in the order they are sent
    public class CreateTreatmentPlanRequest
    {
        public long? ExaminationId { get; set; }

        [Required]
        [MaxLength(200)]
        public string PlanName { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Description { get; set; }

        [Required]
        [MinLength(1)]
        public List<CreateTreatmentPlanStageRequest> Stages { get; set; } = new();
    }

    public class CreateTreatmentPlanStageRequest
    {
        [Required]
        public int? ServiceId { get; set; }

        // Defaults to the service name when left out
        [MaxLength(200)]
        public string? StageName { get; set; }

        [MaxLength(1000)]
        public string? Description { get; set; }

        // The service type (loại dịch vụ) of the session; left out = the service itself. The price of the service line is
        // worked out by the server from the price list (type price, or service price, × quantity).
        public int? ServiceVariantId { get; set; }

        // The doctor's share of the service line's price for this session; left out, the session gets an even share of
        // what the other sessions leave. The sessions of a line together may not cost more than the line's price.
        [Range(0, 1_000_000_000)]
        public decimal? Cost { get; set; }

        // Units of the type (teeth, jaws...) the service line covers; only used when the type has a unit
        [Range(1, 99)]
        public int? Quantity { get; set; }

        public DateOnly? ScheduledDate { get; set; }

        // How long the doctor needs for the session (minutes); left out, the service's estimate is used
        [Range(1, 600)]
        public int? DurationMinutes { get; set; }

        // The doctor who is to do the session; left out, the doctor making the plan does it
        public int? AssignedDoctorId { get; set; }
    }
}
