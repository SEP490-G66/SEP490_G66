namespace OZE.Common.Constants
{
    // Deposit policy of a service variant, or of a service that has no variants.
    // Must match CK_Services_DepositPolicy and CK_ServiceVariants_DepositPolicy.
    public static class DepositPolicyConstants
    {
        // Paid after the service is done, no deposit
        public const string None = "NONE";
        // The receptionist agrees a deposit with the patient case by case
        public const string Allowed = "ALLOWED";
        // The deposit must be paid before the related treatment
        public const string Required = "REQUIRED";

        public static readonly string[] All = { None, Allowed, Required };

        public const int PurposeMaxLength = 500;
    }
}
