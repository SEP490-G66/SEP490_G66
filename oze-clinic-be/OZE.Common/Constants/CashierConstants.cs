namespace OZE.Common.Constants
{
    // Cashier pages (Thanh toán, Đặt cọc, Theo đợt, Ghi nhận thu tiền). Values are the ones the FE uses (utils/cashier.js).
    public static class CashierConstants
    {
        // How a treatment plan is paid; must match CK_TreatmentPlans_PaymentOption
        public static class Option
        {
            public const string Full = "FULL";
            public const string Periods = "PERIODS";
            public const string Deposit = "DEPOSIT";
            public static readonly string[] All = { Full, Periods, Deposit };
        }

        // Kind of one line of a receipt. Not stored: worked out from Payment.Purpose, the invoice and TreatmentPlanStageId.
        public static class LineKind
        {
            public const string Deposit = "DEPOSIT";
            public const string Full = "FULL";
            public const string Period = "PERIOD";
            public const string VisitService = "VISIT_SERVICE";
            public static readonly string[] All = { Deposit, Full, Period, VisitService };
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
            public const int Default = 50;
            public const int Max = 500;
        }

        public static class PeriodStatus
        {
            public const string NotYet = "NOT_YET";
            public const string Paid = "PAID";
            public const string WaitFull = "WAIT_FULL";
            public const string Pending = "PENDING";
            public const string Partial = "PARTIAL";
            public const string Due = "DUE";
        }

        // Why a patient is on top of Thanh toán (Cần thu ngay), most pressing first
        public static class UrgentReason
        {
            // The first session of a plan checked in today: it starts once the deposit is paid
            public const string Deposit = "DEPOSIT";
            // A session paid stage by stage, checked in or chosen today: it starts once paid
            public const string Session = "SESSION";
            // A visit or session finished today with money left
            public const string Finished = "FINISHED";
        }

        // In the order the status column picks the first one that applies
        public static class PatientStatus
        {
            public const string Setup = "SETUP";
            public const string Owed = "OWED";
            public const string Pending = "PENDING";
            public const string Refund = "REFUND";
            public const string Upcoming = "UPCOMING";
            public const string Settled = "SETTLED";
            public static readonly string[] All = { Setup, Owed, Pending, Refund, Upcoming, Settled };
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
            public const string Choose = "CHOOSE";
            public const string Deposit = "DEPOSIT";
            public const string Full = "FULL";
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

        // Status of an imaging order waiting for its money at the desk (prepay before imaging). The imaging module
        // (ImagingRequestConstants) does not set it, so no order is in this status
        public const string ImagingAwaitingPayment = "AwaitingPayment";
        // Notes of a visit invoice opened at check-in for the exam fee (phí khám), paid before the doctor's queue
        public const string ExamFeeInvoiceNote = "Hóa đơn lượt khám, mở khi check-in để thu phí khám";

        // Used when Payment.DepositRate is missing or not a number
        public const decimal DefaultDepositRatePercent = 30m;

        // Lines of one receipt share PT-yyMMdd-xxxxxx; a payment recorded on its own reads as P{id}
        public const string ReceiptCodePrefix = "PT";
        public const string SinglePaymentPrefix = "P";

        public const int SearchMaxLength = 100;
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;
        public const int OptionListSize = 20;
    }
}
