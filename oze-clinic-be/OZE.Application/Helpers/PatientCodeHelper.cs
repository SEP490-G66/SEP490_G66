namespace OZE.Application.Helpers
{
    public static class PatientCodeHelper
    {
<<<<<<< HEAD
        // Format: BN-yyMMdd-XXXXXX (fits Patients.PatientCode NVARCHAR(20)).
        public static string Generate() =>
            $"BN-{ClinicClock.UtcDateTime:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";

        // A provisional record (booked without an account): TAM-yyMMdd-XXXXXX, replaced by a real code at check-in
        public static string GenerateProvisional() =>
            $"TAM-{ClinicClock.UtcDateTime:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
=======
        // Patient codes are "BN" + a running number of 6 digits (BN000001, BN000002, ...); the number comes from the
        // SQL sequence below, so two patients created at the same time never get the same code.
        public const string SequenceName = "PatientCodeNumbers";

        public static string Format(long number) => $"BN{number:D6}";
>>>>>>> main
    }
}
