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

        // Receipt status as the FE shows it, one per payment status
        public static class ReceiptStatus
        {
            public const string Confirmed = "CONFIRMED";
            public const string Pending = "PENDING";
            // A transfer the receptionist marked as not received (wrong amount, no money); SePay never sets it
            public const string Failed = "FAILED";
            public const string Voided = "VOIDED";
            // Legacy payment status, no flow writes it any more
            public const string Refunded = "REFUNDED";
            public static readonly string[] All = { Confirmed, Pending, Failed, Voided, Refunded };
            // Filter only: confirmed receipts reported to the manager (BR-TT-13)
            public const string Reported = "REPORTED";
        }

        // Quản lý phiếu thu, Tất cả các ngày: receipts loaded at a time
        public static class ReceiptPage
        {
            public const int Default = 10;
            public const int Max = 100;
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

        // Thanh toán status column (CashierCalculator.StatusOf): Chưa thu, Chờ xác nhận, Đã thanh toán (also when paid
        // short: the rest is in Công nợ). Deposits to refund have their own screen (Hoàn tiền)
        public static class PatientStatus
        {
            public const string Owed = "OWED";
            public const string Pending = "PENDING";
            public const string Settled = "SETTLED";
            public static readonly string[] All = { Owed, Pending, Settled };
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
        // Notes of a visit invoice opened when the minor surgery of the visit was finished (no invoice before)
        public const string MinorSurgeryInvoiceNote = "Hóa đơn lượt khám, mở khi hoàn thành tiểu phẫu";

        // Lines of one receipt share PT-yyMMdd-xxxxxx; a payment recorded on its own reads as P{id}
        public const string ReceiptCodePrefix = "PT";
        public const string SinglePaymentPrefix = "P";
        // sp_getapplock resource of one receipt (edit, confirm, SePay matcher)
        public const string ReceiptLockPrefix = "receipt:";
        // sp_getapplock resource of one patient's account: receipts taken at the same time for one patient wait for each
        // other, so the first collection of a visit or plan opens its invoice once (taken before any receipt lock)
        public const string PatientLockPrefix = "cashier-patient:";
        public const int ReceiptLockTimeoutMilliseconds = 10000;

        public const int SearchMaxLength = 100;
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;
        public const int OptionListSize = 20;
    }
}
