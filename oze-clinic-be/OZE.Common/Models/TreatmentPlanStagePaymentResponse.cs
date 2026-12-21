namespace OZE.Common.Models
{
    // What a session's invoice lines got paid and still owe: Due 0 = paid
    public class TreatmentPlanStagePaymentResponse
    {
        public long StageId { get; set; }
        public decimal Paid { get; set; }
        public decimal Due { get; set; }
    }
}
