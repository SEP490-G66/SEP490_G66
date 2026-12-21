namespace OZE.Common.Constants
{
    public static class PatientConstants
    {
        // The clinic sees patients from this age: every date of birth entered (account, profile, patient record,
        // family member, booking, walk-in) must be at least this many years ago
        public const int MinBookingAgeYears = 3;

        // Limits shared by every form that takes a person's details, so the same value passes or fails everywhere
        public static class Person
        {
            public const int FullNameMaxLength = 100;
            public const int AddressMaxLength = 500;
            public const int EmailMaxLength = 256;
        }
        // No date of birth before this one is accepted anywhere (same as the frontend)
        public static readonly DateOnly EarliestDateOfBirth = new(1900, 1, 1);

        // Born on or before the same day MinBookingAgeYears years ago (a 29 Feb birthday counts from 28 Feb)
        public static bool IsOldEnoughToBook(DateOnly dateOfBirth, DateOnly today) =>
            dateOfBirth <= today.AddYears(-MinBookingAgeYears);

        public static class Gender
        {
            public const string Male = "Male";
            public const string Female = "Female";
            // Kept only to read older records: new input is Male or Female
            public const string Other = "Other";

            public static readonly string[] AllowedGenders = { Male, Female };

            public static bool TryNormalize(string? gender, out string? normalized)
            {
                if (string.IsNullOrWhiteSpace(gender))
                {
                    normalized = null;
                    return true;
                }

                var trimmed = gender.Trim();
                var matched = AllowedGenders.FirstOrDefault(g => string.Equals(g, trimmed, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    normalized = matched;
                    return true;
                }

                normalized = null;
                return false;
            }
        }

        // A family member booked for by an account holder ("người thân")
        public static class Relationship
        {
            public const string Child = "CHILD";
            public const string Father = "FATHER";
            public const string Mother = "MOTHER";
            public const string Spouse = "SPOUSE";
            public const string Sibling = "SIBLING";
            public const string Other = "OTHER";

            public static readonly string[] All = { Child, Father, Mother, Spouse, Sibling, Other };

            public static bool TryNormalize(string? value, out string normalized)
            {
                normalized = All.FirstOrDefault(r => string.Equals(r, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
                return normalized.Length > 0;
            }
        }

        // An account holder keeps at most this many family members
        public const int MaxDependents = 10;

        public static class BloodType
        {
            public const string APositive = "A+";
            public const string ANegative = "A-";
            public const string BPositive = "B+";
            public const string BNegative = "B-";
            public const string ABPositive = "AB+";
            public const string ABNegative = "AB-";
            public const string OPositive = "O+";
            public const string ONegative = "O-";

            public static readonly string[] AllowedBloodTypes = { APositive, ANegative, BPositive, BNegative, ABPositive, ABNegative, OPositive, ONegative };

            public static bool TryNormalize(string? bloodType, out string? normalized)
            {
                if (string.IsNullOrWhiteSpace(bloodType))
                {
                    normalized = null;
                    return true;
                }

                var trimmed = bloodType.Trim();
                var matched = AllowedBloodTypes.FirstOrDefault(b => string.Equals(b, trimmed, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    normalized = matched;
                    return true;
                }

                normalized = null;
                return false;
            }
        }

        public static class MedicalProfile
        {
            public static readonly string[] AllowedRecordTypes = { "History", "Condition", "Allergy", "Medication" };
            public static readonly string[] AllowedSeverities = { "Mild", "Moderate", "Severe" };
            public static readonly string[] AllowedStatuses = { "Active", "Resolved", "Discontinued" };
            public const string AllergyType = "Allergy";
            public const string ActiveStatus = "Active";

            public static bool TryNormalizeRecordType(string? recordType, out string? normalized)
            {
                if (string.IsNullOrWhiteSpace(recordType))
                {
                    normalized = null;
                    return false;
                }

                var trimmed = recordType.Trim();
                var matched = AllowedRecordTypes.FirstOrDefault(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    normalized = matched;
                    return true;
                }

                normalized = null;
                return false;
            }

            public static bool TryNormalizeSeverity(string? severity, out string? normalized)
            {
                if (string.IsNullOrWhiteSpace(severity))
                {
                    normalized = null;
                    return true;
                }

                var trimmed = severity.Trim();
                var matched = AllowedSeverities.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    normalized = matched;
                    return true;
                }

                normalized = null;
                return false;
            }

            public static bool TryNormalizeStatus(string? status, out string? normalized)
            {
                if (string.IsNullOrWhiteSpace(status))
                {
                    normalized = "Active";
                    return true;
                }

                var trimmed = status.Trim();
                var matched = AllowedStatuses.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    normalized = matched;
                    return true;
                }

                normalized = null;
                return false;
            }
        }
    }
}
