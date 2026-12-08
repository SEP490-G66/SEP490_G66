namespace OZE.Application.Helpers
{
    public static class PatientCodeHelper
    {
        // Patient codes are "BN" + a running number of 6 digits (BN000001, BN000002, ...); the number comes from the
        // SQL sequence below, so two patients created at the same time never get the same code.
        public const string SequenceName = "PatientCodeNumbers";

        public static string Format(long number) => $"BN{number:D6}";
    }
}
