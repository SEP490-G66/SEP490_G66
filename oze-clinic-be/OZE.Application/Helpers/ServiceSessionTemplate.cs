using System.Text.Json;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.Application.Helpers
{
    // A treatment template, kept as a JSON list in Service.SessionTemplate (a service without variants) or
    // ServiceVariant.SessionTemplate (a variant): each session with what is done and the amount collected then
    public static class ServiceSessionTemplate
    {
        public const int MaxSessions = 20;
        // Same limit as a plan session's name (TreatmentPlanStage.StageName)
        public const int MaxContentLength = 200;

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public static List<ServiceSessionTemplateItemDto> Read(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<ServiceSessionTemplateItemDto>();
            try
            {
                return JsonSerializer.Deserialize<List<ServiceSessionTemplateItemDto>>(json, Json) ?? new List<ServiceSessionTemplateItemDto>();
            }
            catch (JsonException)
            {
                return new List<ServiceSessionTemplateItemDto>();
            }
        }

        // Error message, or null when the template can be saved (an empty list is valid: it removes the template).
        // price: the price of the service or variant the template is for; the sessions add up to it.
        public static string? Validate(IReadOnlyList<ServiceSessionTemplateItemDto>? sessions, decimal price)
        {
            if (sessions == null || sessions.Count == 0) return null;
            if (sessions.Count > MaxSessions) return ErrorConstants.ServiceMessage.SessionTemplateTooManySessions;
            if (sessions.Any(s => string.IsNullOrWhiteSpace(s.Content) || s.Content.Trim().Length > MaxContentLength))
                return ErrorConstants.ServiceMessage.SessionTemplateContentInvalid;
            if (InPercent(sessions))
                return sessions.Any(s => s.Percent < 0 || s.Percent > 100) || sessions.Sum(s => s.Percent) != 100
                    ? ErrorConstants.ServiceMessage.SessionTemplatePercentInvalid
                    : null;
            if (sessions.Any(s => s.Amount < 0 || s.Amount != decimal.Truncate(s.Amount)) || sessions.Sum(s => s.Amount) != price)
                return ErrorConstants.ServiceMessage.SessionTemplateAmountInvalid;
            return null;
        }

        // Sent the way templates were before amounts: percents and no amount
        private static bool InPercent(IReadOnlyList<ServiceSessionTemplateItemDto> sessions) =>
            sessions.All(s => s.Amount == 0) && sessions.Any(s => s.Percent != 0);

        // The sessions with their amounts: a template sent in percent gets the amounts worked out from the price (rounded
        // down to thousands, the last session that collects anything takes the rest); one sent in amounts is kept as is
        public static List<ServiceSessionTemplateItemDto> FromPercent(IReadOnlyList<ServiceSessionTemplateItemDto> sessions, decimal price)
        {
            var result = sessions.Select(s => new ServiceSessionTemplateItemDto { Content = s.Content, Amount = s.Amount, Percent = s.Percent }).ToList();
            if (!InPercent(sessions)) return result;
            foreach (var session in result) session.Amount = Math.Floor(price * session.Percent / 100 / 1000) * 1000;
            var last = result.FindLastIndex(s => s.Percent > 0);
            result[last].Amount += price - result.Sum(s => s.Amount);
            return result;
        }

        // After a price change: the last session takes the difference, so the sessions still add up to the new price;
        // when the other sessions alone are more than the new price, the template is removed
        public static string? Reprice(string? json, decimal price)
        {
            var sessions = Read(json);
            if (sessions.Count == 0) return null;
            var others = sessions.Take(sessions.Count - 1).Sum(s => s.Amount);
            if (others > price) return null;
            sessions[^1].Amount = price - others;
            return Write(sessions);
        }

        public static string? Write(IReadOnlyList<ServiceSessionTemplateItemDto>? sessions) =>
            sessions == null || sessions.Count == 0
                ? null
                : JsonSerializer.Serialize(sessions.Select(s => new ServiceSessionTemplateItemDto { Content = s.Content.Trim(), Amount = s.Amount, Percent = s.Percent }).ToList(), Json);
    }
}
