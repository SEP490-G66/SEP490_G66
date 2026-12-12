namespace OZE.Common.Constants
{
    // Cashier pages (Thanh toán, Theo đợt, Ghi nhận thu tiền). Values are the ones the FE uses (utils/cashier.js).
    // The patient always pays after the work: a session once it is done, a visit once it is over.
    public static class CashierConstants
    {
        // Kind of one line of a receipt. Not stored: worked out from the invoice and TreatmentPlanStageId.
        public static class LineKind
        {
            // Money taken on a plan as a whole (receipts made before sessions were paid one by one); it covers the
            // sessions done, in order. New receipts never take it.
            public const string Plan = "PLAN";
            public const string Period = "PERIOD";
            public const string VisitService = "VISIT_SERVICE";
            public static readonly string[] All = { Plan, Period, VisitService };
        }

        // Receipt status as the FE shows it; REJECTED is a FAILED payment
        public static class ReceiptStatus
        {
            public const string Confirmed = "CONFIRMED";
            public const string Pending = "PENDING";
            public const string Rejected = "REJECTED";
            public const string Voided = "VOIDED";
            public static readonly string[] All = { Confirmed, Pending, Rejected, Voided };
        }

        public static class PeriodStatus
        {
            public const string NotYet = "NOT_YET";
            public const string Paid = "PAID";
            public const string Pending = "PENDING";
            public const string Partial = "PARTIAL";
            public const string Due = "DUE";
        }

        // Why a patient is on top of Thanh toán (Cần thu ngay)
        public static class UrgentReason
        {
            // A visit or session finished today with money left
            public const string Finished = "FINISHED";
        }

        // In the order the status column picks the first one that applies
        public static class PatientStatus
        {
            public const string Owed = "OWED";
            public const string Pending = "PENDING";
            public const string Refund = "REFUND";
            public const string Upcoming = "UPCOMING";
            public const string Settled = "SETTLED";
            public static readonly string[] All = { Owed, Pending, Refund, Upcoming, Settled };
        }

        // Công nợ filter: days since the debt started
        public static class DebtAge
        {
            public const string Under7 = "lt7";
            public const string From7To30 = "7to30";
            public const string Over30 = "gt30";
            public static readonly string[] All = { Under7, From7To30, Over30 };
        }

        // Main button of a plan
        public static class Action
        {
            public const string Collect = "COLLECT";
            public const string View = "VIEW";
        }

        // Plans the cashier works on; Draft / Proposed are not agreed yet, Cancelled / Superseded are closed
        public static readonly string[] PlanStatuses =
        {
            TreatmentPlanConstants.Approved,
            TreatmentPlanConstants.InProgress,
            TreatmentPlanConstants.Completed
        };

        // Notes of a visit invoice opened at check-in for the exam fee (phí khám), paid after the visit
        public const string ExamFeeInvoiceNote = "Hóa đơn lượt khám, mở khi check-in để thu phí khám";

        // Lines of one receipt share PT-yyMMdd-xxxxxx; a payment recorded on its own reads as P{id}
        public const string ReceiptCodePrefix = "PT";
        public const string SinglePaymentPrefix = "P";

        public const int SearchMaxLength = 100;
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;
        public const int OptionListSize = 20;
    }
}
