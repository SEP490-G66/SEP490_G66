namespace OZE.Common.Constants
{
    public static class ImagingRequestConstants
    {
        // Must match CK_ImagingRequests_Status in ImagingRequestConfiguration.
        // Ordered by the doctor, not paid yet: the technician does not see it until the patient pays at the desk
        public const string AwaitingPayment = "AwaitingPayment";
        public const string Pending = "Pending";
        public const string InProgress = "InProgress";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";

        // BR-081: the technician queue shows these statuses in request-time order.
        public static readonly string[] QueueStatuses = { Pending, InProgress };
        // Requests shown on the technician history page
        public static readonly string[] HistoryStatuses = { Completed, Cancelled };
        public const int HistoryDefaultPageSize = 10;
        public const int HistoryMaxPageSize = 100;

        // Doctor review of the pictures ("Duyệt kết quả chụp")
        public const string ReviewPending = "Pending";
        public const string ReviewApproved = "Approved";
        public const string ReviewRetake = "Retake";
        public const string ReviewCancelled = "Cancelled";
        public static readonly string[] ReviewStatuses = { ReviewPending, ReviewApproved, ReviewRetake, ReviewCancelled };
        public const int ReviewListLimit = 200;
        public const int RetakeReasonMaxLength = 500;
        public const string RetakeNotePrefix = "Retake of IR-{0}: {1}";

        // Pictures uploaded by hand (F-IMG-05)
        public static readonly string[] UploadExtensions = { ".png", ".jpg", ".jpeg", ".dcm" };
        public const int UploadMaxFiles = 10;
        public const long UploadMaxFileBytes = 20 * 1024 * 1024;
        // Whole multipart body: the largest valid upload plus 1 MB for the form boundaries and headers
        public const long UploadMaxRequestBytes = UploadMaxFiles * UploadMaxFileBytes + 1024 * 1024;
        public const string UploadFolderPrefix = "manual";
        public const string DicomMimeType = "application/dicom";

<<<<<<< HEAD
        // Imaging services are the active services done in the X-ray room (RoomTypeConstants.XRay)
        public const string ImagingRoomType = "XRay";
=======
        // BR-190
        public const string PeriapicalXRay = "Periapical X-ray";
        public const string Panoramic = "Panoramic";
        public const string Cephalometric = "Cephalometric";
        public const string Cbct = "CBCT";
        public const string IntraoralPhoto = "Intraoral Photo";

        // Vietnamese names shown for orders made before imaging services were kept in the database (same as the FE labels)
        public static readonly IReadOnlyDictionary<string, string> ImagingTypeLabels = new Dictionary<string, string>
        {
            [PeriapicalXRay] = "Phim quanh chóp",
            [Panoramic] = "Phim toàn cảnh (Panorama)",
            [Cephalometric] = "Phim sọ nghiêng",
            [Cbct] = "CT Cone beam (CBCT)",
            [IntraoralPhoto] = "Ảnh chụp trong miệng",
        };

        public static readonly string[] ImagingTypes =
        {
            PeriapicalXRay, Panoramic, Cephalometric, Cbct, IntraoralPhoto
        };
>>>>>>> main

        public const int ImagingTypeMaxLength = 50;
        public const int TargetAreaMaxLength = 200;
        public const int ClinicalIndicationMaxLength = 500;
        public const int CancelReasonMaxLength = 500;

        public const string InProgressExaminationStatus = "InProgress";

        // The simulator signs the body of each webhook with this shared secret (HMAC SHA256)
        public const string WebhookSecretConfigKey = "XRaySimulator:WebhookSecret";
        public const string WebhookSignaturePrefix = "sha256=";
        // Only used on a development machine that has no secret configured; any other environment must configure its own
        // It is the simulator's own development secret, so the two work together on a fresh machine
        public const string DevelopmentWebhookSecret = "oze-sim-webhook-secret-2026";

    }
}
