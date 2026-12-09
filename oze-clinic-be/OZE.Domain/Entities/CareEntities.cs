namespace OZE.Domain.Entities
{
    // One call the receptionist made about a follow-up visit, kept as a history (never edited)
    public class FollowUpContact
    {
        public long Id { get; set; }
        public long ExaminationId { get; set; }
        // Booked, CallBack, Unreachable, Declined
        public string Outcome { get; set; } = string.Empty;
        public string? Note { get; set; }
        public DateOnly? CallBackDate { get; set; }
        public string CreatedByUserId { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }

        public virtual Examination Examination { get; set; } = null!;
    }

    // The manager's end-of-day check of all cash drawers and transfers; once confirmed the day is closed
    public class DailyReconciliation
    {
        public long Id { get; set; }
        public DateOnly ClinicDate { get; set; }
        public int SessionCount { get; set; }
        public decimal CashCollected { get; set; }
        public decimal CashExpected { get; set; }
        public decimal CashCounted { get; set; }
        public decimal CashDifference { get; set; }
        public decimal TransferConfirmed { get; set; }
        public int PendingTransferCount { get; set; }
        public decimal PendingTransferAmount { get; set; }
        public decimal RefundTotal { get; set; }
        public string? Notes { get; set; }
        public string ConfirmedByUserId { get; set; } = string.Empty;
        public DateTimeOffset ConfirmedAt { get; set; }
    }
}
