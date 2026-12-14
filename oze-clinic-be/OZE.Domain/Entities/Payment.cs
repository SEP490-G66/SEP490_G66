namespace OZE.Domain.Entities
{
    public class Payment
    {
        public long Id { get; set; }
        public long InvoiceId { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public string PaymentStatus { get; set; } = "PENDING";
        // Lines of one cashier receipt share this code (PT-yyMMdd-000001); null for payments recorded one by one
        public string? ReceiptCode { get; set; }
        // Set when the line pays one treatment session (đợt) of the plan
        public long? TreatmentPlanStageId { get; set; }
        // What this line pays, as a JSON array of ids: invoice lines of the visit (VISIT_SERVICE) or procedures of the
        // session (PERIOD). Null for lines paid by amount only (older receipts)
        public string? PaidItems { get; set; }
        // Who took the money at the desk (ConfirmedByUserId is who confirmed it)
        public string? CreatedByUserId { get; set; }
        public DateTimeOffset? PaidAt { get; set; }
        public string? ConfirmedByUserId { get; set; }
        public string? Notes { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        // Why a waiting transfer was rejected, or why a receipt taken by mistake was voided
        public string? StatusReason { get; set; }
        public string? VoidedByUserId { get; set; }
        public DateTimeOffset? VoidedAt { get; set; }
        // A receipt taken by mistake in a shift already closed: reported to the manager, who voids it
        public string? ReportNote { get; set; }
        public string? ReportedByUserId { get; set; }
        public DateTimeOffset? ReportedAt { get; set; }

        public virtual Invoice Invoice { get; set; } = null!;
        public virtual TreatmentPlanStage? TreatmentPlanStage { get; set; }
    }
}
