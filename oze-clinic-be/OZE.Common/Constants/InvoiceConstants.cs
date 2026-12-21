namespace OZE.Common.Constants
{
    public static class InvoiceConstants
    {
        // Upper bounds so amounts fit decimal(18,2) with room for totals
        public const double MaxUnitPrice = 1_000_000_000;
        public const int MaxQuantity = 999;

        // Must match CK_Invoices_PaymentStatus in InvoiceConfiguration (distinct from Payment.PaymentStatus)
        public const string Unpaid = "UNPAID";
        public const string PendingConfirmation = "PENDING_CONFIRMATION";
        public const string Paid = "PAID";
        public const string PartiallyPaid = "PARTIALLY_PAID";
        public const string PartiallyRefunded = "PARTIALLY_REFUNDED";
        public const string Refunded = "REFUNDED";
        public const string Cancelled = "CANCELLED";

        public const string NumberPrefix = "INV";

        // Non-cancelled invoices — used for AD-3 uniqueness and list filters
        public static readonly string[] OpenStatuses =
        {
            Unpaid,
            PendingConfirmation,
            PartiallyPaid,
            Paid,
            PartiallyRefunded,
            Refunded
        };

        public static readonly string[] AllStatuses =
        {
            Unpaid,
            PendingConfirmation,
            PartiallyPaid,
            Paid,
            PartiallyRefunded,
            Refunded,
            Cancelled
        };

        // Invoice list filter by money collected (confirmed payments, refunds not subtracted)
        public static class Collection
        {
            public const string Received = "received";
            public const string Paid = "paid";
            public const string Partial = "partial";

            public static readonly string[] All = { Received, Paid, Partial };
        }
    }
}
