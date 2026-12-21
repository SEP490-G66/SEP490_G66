namespace OZE.Common.Models
{
    // A service (and type) of a plan already started in another version: a session done, being done or invoiced there
    public class TreatmentPlanStartedServiceResponse
    {
        public int? ServiceId { get; set; }
        public int? ServiceVariantId { get; set; }
    }
}
