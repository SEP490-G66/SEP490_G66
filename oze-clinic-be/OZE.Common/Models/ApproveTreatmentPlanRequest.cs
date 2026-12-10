namespace OZE.Common.Models
{
    // The services (sessions) of the proposed plan the patient agreed to; the others are dropped.
    // Left empty, the patient agreed to all of them.
    public class ApproveTreatmentPlanRequest
    {
        public List<long>? AcceptedStageIds { get; set; }
    }
}
