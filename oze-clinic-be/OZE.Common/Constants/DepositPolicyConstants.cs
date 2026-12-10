namespace OZE.Common.Constants
{
    // When a service variant (or a service that has no variants) is paid. Must match CK_Services_DepositPolicy and
    // CK_ServiceVariants_DepositPolicy.
    public static class DepositPolicyConstants
    {
        // Paid after the service is done (trả sau), no deposit
        public const string None = "NONE";
        // The receptionist agrees a deposit with the patient case by case
        public const string Allowed = "ALLOWED";
        // A deposit (DepositPercent of the price) is paid before the first session of the plan (đặt cọc)
        public const string Required = "REQUIRED";
        // Each session of the plan is paid before it is done (trả theo giai đoạn)
        public const string Staged = "STAGED";

        public static readonly string[] All = { None, Allowed, Required, Staged };

        public const int PurposeMaxLength = 500;
    }
}
