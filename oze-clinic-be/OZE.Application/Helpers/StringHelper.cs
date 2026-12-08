using System.Globalization;
using System.Text;

namespace OZE.Application.Helpers
{
    public static class StringHelper
    {
        /// <summary>
        /// Removes Vietnamese diacritics and converts special Vietnamese characters like đ/Đ.
        /// Used to satisfy BR-112 (case-insensitive and diacritic-insensitive search).
        /// </summary>
        public static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var normalizedString = text.Normalize(NormalizationForm.FormD);
            var stringBuilder = new StringBuilder(normalizedString.Length);

            foreach (var c in normalizedString)
            {
                var unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(c);
                if (unicodeCategory != UnicodeCategory.NonSpacingMark)
                {
                    stringBuilder.Append(c);
                }
            }

            return stringBuilder.ToString()
                .Normalize(NormalizationForm.FormC)
                .Replace('đ', 'd')
                .Replace('Đ', 'D');
        }

        // Two spellings of one person's name: case, accents and extra spaces are ignored
        public static bool SameName(string? a, string? b)
        {
            static string Key(string? s) => string.Join(' ', RemoveDiacritics(s ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
            var left = Key(a);
            return left.Length > 0 && left == Key(b);
        }
    }
}
