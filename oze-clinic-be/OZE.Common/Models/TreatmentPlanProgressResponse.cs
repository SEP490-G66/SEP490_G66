namespace OZE.Common.Models
{
    public class TreatmentPlanProgressResponse
    {
        public long TreatmentPlanId { get; set; }
        public string? PlanName { get; set; }
        public string Status { get; set; } = string.Empty;
        public int PlanVersion { get; set; }
        public string? Description { get; set; }
        public long ExaminationId { get; set; }
        public int PatientId { get; set; }
        public string? PatientName { get; set; }
        public int CreatedByDoctorId { get; set; }
        public string? CreatedByDoctorName { get; set; }
        public decimal EstimatedTotalCost { get; set; }
        // What the completed stages cost: the actual cost, or the estimate when none was entered
        public decimal CompletedCost { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ApprovedAt { get; set; }
        public string? CancellationReason { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public int TotalStages { get; set; }
        public int CompletedStages { get; set; }
        public int CancelledStages { get; set; }
        /// <summary>
        /// BR-134: completed stages / stages that are not cancelled (0–100).
        /// </summary>
        public decimal ProgressPercent { get; set; }
        // The stage in progress, otherwise the first scheduled one; null when nothing is left to do
        public TreatmentPlanStageResponse? NextStage { get; set; }
        public List<TreatmentPlanStageResponse> Stages { get; set; } = new();
        // Services (and types) already started in an earlier version of this plan (a session done, being done or invoiced
        // there): the last session still to do of such a service carries the money left, so it is not removed
        public List<TreatmentPlanStartedServiceResponse> StartedInOtherVersions { get; set; } = new();
    }
}

namespace OZE.Common.Models
{
    // Body of "do the next session today": the examination going on
    public class DoSessionTodayRequest
    {
        public long ExaminationId { get; set; }
    }

    public class DoSessionTodayResponse
    {
        public TreatmentPlanProgressResponse Plan { get; set; } = new();
    }
}
