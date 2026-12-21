using System.Text.Json;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.Application.Helpers
{
    // The treatment template of a service, kept as a JSON list in Service.SessionTemplate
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

        // Error message, or null when the template can be saved (an empty list is valid: it removes the template)
        public static string? Validate(IReadOnlyList<ServiceSessionTemplateItemDto>? sessions)
        {
            if (sessions == null || sessions.Count == 0) return null;
            if (sessions.Count > MaxSessions) return ErrorConstants.ServiceMessage.SessionTemplateTooManySessions;
            if (sessions.Any(s => string.IsNullOrWhiteSpace(s.Content) || s.Content.Trim().Length > MaxContentLength))
                return ErrorConstants.ServiceMessage.SessionTemplateContentInvalid;
            if (sessions.Any(s => s.Percent < 0 || s.Percent > 100) || sessions.Sum(s => s.Percent) != 100)
                return ErrorConstants.ServiceMessage.SessionTemplatePercentInvalid;
            return null;
        }

        public static string? Write(IReadOnlyList<ServiceSessionTemplateItemDto>? sessions) =>
            sessions == null || sessions.Count == 0
                ? null
                : JsonSerializer.Serialize(sessions.Select(s => new ServiceSessionTemplateItemDto { Content = s.Content.Trim(), Percent = s.Percent }).ToList(), Json);
    }
}
