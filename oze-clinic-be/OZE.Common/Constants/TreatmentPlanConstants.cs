namespace OZE.Common.Constants
{
    public static class TreatmentPlanConstants
    {
        // Số lượng of a service line (units of its type); must match CK_TreatmentPlanStages_Quantity
        public const int MinQuantity = 1;
        public const int MaxQuantity = 99;

        // Must match CK_TreatmentPlans_Status in TreatmentPlanConfiguration
        public const string Draft = "Draft";
        public const string Proposed = "Proposed";
        public const string Approved = "Approved";
        public const string InProgress = "InProgress";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";
        public const string Superseded = "Superseded";
        // The patient did not agree to the plan shown in the visit; it stays on the examination as history
        public const string Rejected = "Rejected";

        public static readonly string[] PlanStatuses =
        {
            Draft, Proposed, Approved, InProgress, Completed, Cancelled, Superseded, Rejected
        };

        // Not yet agreed or rejected by the patient: the visit cannot end while its plan is one of these
        public static readonly string[] UndecidedStatuses = { Draft, Proposed };

        // Units a procedure of a treatment session is counted in
        public static readonly string[] ProcedureUnits = { "Răng", "Hàm", "Lần", "Buổi", "Gói", "Trụ", "Phim", "Bộ", "Ống", "Cái" };
        public const int ProcedureNameMaxLength = 300;
        public const int ProcedureMaxQuantity = 1000;
        public const int ProcedureDescriptionMaxLength = 500;
        public const decimal ProcedureMaxUnitPrice = 1_000_000_000m;
        // Highest actual cost a doctor can record for a session or stage
        public const decimal MaxActualCost = 1_000_000_000m;
        public const int StageResultMaxLength = 2000;

        // A plan in one of these is still being worked on; an examination holds at most one
        // A doctor is suggested for a session when they have shifts in the service's kind of room in this window
        public const int DoctorSuggestionPastDays = 90;
        public const int DoctorSuggestionFutureDays = 60;

        public static readonly string[] OpenStatuses = { Draft, Proposed, Approved, InProgress };

        // Reason written on the appointments of the sessions dropped when the plan is cancelled (shown to staff and patient)
        public const string SessionAppointmentCancelReason = "Kế hoạch điều trị đã huỷ";

        // Written on a session the patient did not agree to when the plan was approved
        public const string DeclinedByPatientNote = "Bệnh nhân không đồng ý làm dịch vụ này";

        // Must match CK_TreatmentPlanStages_Status in TreatmentPlanStageConfiguration
        // Stored without space (InProgress) to match existing DB check constraints.
        public static class StageStatus
        {
            public const string Scheduled = "Scheduled";
            public const string InProgress = "InProgress";
            public const string Completed = "Completed";
            public const string Cancelled = "Cancelled";

            public static readonly string[] All = { Scheduled, InProgress, Completed, Cancelled };
        }
    }
}
