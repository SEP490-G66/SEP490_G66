namespace OZE.Common.Constants
{
    public static class QueueConstants
    {
        // Must match CK_QueueEntries_QueueType in QueueEntryConfiguration.
        public const string ExaminationType = "Examination";
        public const string ImagingType = "Imaging";
        // Not used by any flow today; kept because the check constraint and older rows know it
        public const string TreatmentType = "Treatment";
        // The minor surgery room's queue: a patient whose examination is finished and who is sent there (same visit)
        public const string MinorSurgeryType = "MinorSurgery";

        // Must match CK_QueueEntries_Status in QueueEntryConfiguration. Every queue (examination, imaging, minor surgery)
        // goes WAITING -> CALLED -> ATTENDED ("Có mặt") -> IN_PROGRESS -> COMPLETED, done by the room's own staff.
        public const string Waiting = "WAITING";
        // The room's staff called the patient
        public const string Called = "CALLED";
        // Called and not there ("Vắng mặt"): behind everyone who was not skipped, and can be called again
        public const string Skipped = "SKIPPED";
        // Skipped more than Queue.MaxSkips times before being examined, or never served by the end of the day
        public const string NoShow = "NO_SHOW";
        // The room's staff confirmed the patient is in the room ("Có mặt"), not started yet
        public const string Attended = "ATTENDED";
        public const string InProgress = "IN_PROGRESS";
        public const string Completed = "COMPLETED";
        // Examination queue only: the patient is at imaging; back to WAITING once the imaging entry is COMPLETED
        public const string Paused = "PAUSED";
        // The entry has nothing left to do: the imaging order was cancelled, or the visit was cancelled
        public const string Cancelled = "CANCELLED";

        // A patient of the examination queue back from the X-ray (DoctorRoomPatientResponse.ImagingStage)
        public const string ImagingStageDone = "DONE";

        // Still open: on the board, paused at imaging, or being served
        public static readonly string[] ActiveStatuses = { Waiting, Called, Skipped, Attended, InProgress, Paused };

        // Can be called by the room's staff
        public static readonly string[] CallableStatuses = { Waiting, Skipped };

        // The room's staff is busy with this patient: no one else can be called
        public static readonly string[] BusyStatuses = { Called, Attended, InProgress };

        // A chosen number was called while others wait ahead of it: the caller confirms and calls again with force
        public const string CallOutOfOrderCode = "QUEUE_CALL_OUT_OF_ORDER";

        // Missed calls allowed before an unexamined patient of the examination queue becomes NO_SHOW (Queue.MaxSkips)
        public const int DefaultMaxSkips = 3;

        // Queue numbers are handed out one at a time per queue and day
        public const string NumberLockPrefix = "queue-number:";
        public const int NumberLockTimeoutMilliseconds = 10000;

        // The public board shows only the first letter of each word of the patient's name
        public const char MaskCharacter = '*';
        public const int MaskedLength = 3;
    }
}
