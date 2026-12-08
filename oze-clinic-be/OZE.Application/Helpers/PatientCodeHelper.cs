using System.Security.Cryptography;

namespace OZE.Application.Helpers
{
    public static class PatientCodeHelper
    {
        // Format: BN-yyMMdd-XXXXXX (fits Patients.PatientCode NVARCHAR(20)).
        public static string Generate() =>
            $"BN-{ClinicClock.UtcDateTime:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";

        // A provisional record (booked without an account): TAM-yyMMdd-XXXXXX, replaced by a real code at check-in
        public static string GenerateProvisional() =>
            $"TAM-{ClinicClock.UtcDateTime:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
    }
}
