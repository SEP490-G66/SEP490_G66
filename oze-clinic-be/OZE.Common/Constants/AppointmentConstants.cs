namespace OZE.Common.Constants
{
    public static class AppointmentConstants
    {
        // Services (and variants) one booking may list
        public const int MaxServicesPerBooking = 10;
        public const string TooManyServicesMessage = "A booking can have at most 10 services.";
        // Unique indexes of Appointments; the repository tells the two apart when a save breaks one of them
        public const string DoctorSlotIndex = "UX_Appointments_Doctor_Date_SlotStart";
        public const string IdempotencyKeyIndex = "UX_Appointments_IdempotencyKey";
        // Idempotency-Key header of a booking request: a client-made id (a UUID), letters, digits, '-' and '_'
        public const string IdempotencyKeyHeader = "Idempotency-Key";
        public const int IdempotencyKeyMinLength = 8;
        public const int IdempotencyKeyMaxLength = 64;

        // Must match the check constraint CK_Appointments_Status in AppointmentConfiguration
        public const string CancelledStatus = "CANCELLED";
        public const string NoShowStatus = "NO_SHOW";
        public const string PendingStatus = "PENDING";
        public const string ConfirmedStatus = "CONFIRMED";
        public const string CheckedInStatus = "CHECKED_IN";
        public const string InServiceStatus = "IN_SERVICE";
        // Today's bookings of a guest (provisional record) that keep the same phone from a walk-in
        public static readonly string[] GuestBlockingStatuses = { PendingStatus, ConfirmedStatus, CheckedInStatus, InServiceStatus };
        public const string CompletedStatus = "COMPLETED";

        // A patient may have only one appointment that is not finished: it stays in the way until it is completed,
        // cancelled or marked NO_SHOW. Not the same as "open" in AppointmentService, which is only pending or confirmed.
        public static readonly string[] UnfinishedStatuses = { PendingStatus, ConfirmedStatus, CheckedInStatus, InServiceStatus };
        // Upcoming appointments the desk must follow up when a service they use is turned off; checked-in / in-service
        // visits are already under way and keep their services
        public static readonly string[] ServiceDeactivationAffectedStatuses = { PendingStatus, ConfirmedStatus };

        // Longest range GET api/appointments/available-days computes in one request (two months)
        public const int AvailableDaysMaxRange = 62;

        // An online booking must be confirmed by the desk at least this long before its time; after that it is cancelled
        // Used when Booking.ConfirmCutoffHours is missing from the settings
        public const int DefaultConfirmCutoffHours = 1;
        public const string ExpiredReason = "Quá hạn xác nhận";

        // End of day (Clinic.EndOfDayTime): the visits of the day still open are closed
        public const string DefaultEndOfDayTime = "21:00";
        public const string EndOfDayPendingReason = "Hết ngày khám, lịch chưa được xác nhận";
        public const string EndOfDayUnpaidReason = "Không thanh toán phí khám trong ngày";
        public const string EndOfDayNotSeenReason = "Hết giờ làm việc, chưa được khám";

        // Groups of the list of patients the front desk has to deal with after a doctor ended the shift
        public const string AttentionWaiting = "WAITING";
        public const string AttentionUpcoming = "UPCOMING";

        // Why a PENDING appointment is overdue for confirmation
        public const string PendingVisitSoon = "VISIT_SOON";
        public const string PendingWaitingTooLong = "WAITING_TOO_LONG";

        // Must match the check constraint CK_Appointments_Type
        public const string BookedType = "BOOKED";
        public const string WalkInType = "WALK_IN";
    }
}
