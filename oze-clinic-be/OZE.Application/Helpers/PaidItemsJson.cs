using System.Text.Json;

namespace OZE.Application.Helpers
{
    // Payment.PaidItems: the ids of the items one receipt line pays, stored as a JSON array ("[656,693]")
    public static class PaidItemsJson
    {
        public static string? Write(IEnumerable<long>? ids)
        {
            var list = ids?.Distinct().OrderBy(id => id).ToList();
            return list is { Count: > 0 } ? JsonSerializer.Serialize(list) : null;
        }

        public static List<long> Read(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<long>();
            try
            {
                return JsonSerializer.Deserialize<List<long>>(json) ?? new List<long>();
            }
            catch (JsonException)
            {
                return new List<long>();
            }
        }
    }
}
