namespace OZE.Common.Models
{
    // The procedures of a minor surgery turn, as the surgery doctor saves them (the whole list each time)
    public class SaveMinorSurgeryProceduresRequest
    {
        // Same fields as a treatment session's procedure; quantity and unit are not used (one of each)
        public List<TreatmentProcedureRequest>? Procedures { get; set; }
    }

    public class MinorSurgeryResponse
    {
        public long QueueEntryId { get; set; }
        public long AppointmentId { get; set; }
        // Status of the minor surgery queue entry (ATTENDED, IN_PROGRESS, COMPLETED)
        public string Status { get; set; } = string.Empty;
        // Status of the visit: IN_SERVICE until the surgery is finished, then COMPLETED
        public string AppointmentStatus { get; set; } = string.Empty;
        public List<MinorSurgeryProcedureResponse> Procedures { get; set; } = new();
        public decimal Total { get; set; }
    }
}
