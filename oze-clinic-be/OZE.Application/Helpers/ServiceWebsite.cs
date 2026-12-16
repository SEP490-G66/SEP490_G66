using System.Text.Json;
using System.Text.RegularExpressions;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // Public website content of a service: the columns of Service <-> ServiceWebsiteDto (benefits and steps are JSON lists)
    public static class ServiceWebsite
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private static readonly Regex SlugPattern = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.Compiled);

        public static ServiceWebsiteDto ToDto(Service service) => new()
        {
            Show = service.ShowOnWebsite,
            Slug = service.Slug,
            Order = service.WebsiteOrder,
            ImageUrl = service.ImageUrl,
            Details = service.WebsiteDetails,
            Benefits = Read<WebsiteBenefitDto>(service.WebsiteBenefits),
            Steps = Read<WebsiteStepDto>(service.WebsiteSteps)
        };

        public static WebsiteServiceResponse ToResponse(Service service) => new()
        {
            Id = service.Id,
            ServiceCode = service.ServiceCode,
            Slug = service.Slug ?? string.Empty,
            ServiceName = service.ServiceName,
            Description = service.Description,
            ImageUrl = service.ImageUrl,
            Details = service.WebsiteDetails,
            Benefits = Read<WebsiteBenefitDto>(service.WebsiteBenefits),
            Steps = Read<WebsiteStepDto>(service.WebsiteSteps),
            Variants = service.Variants
                .Where(v => v.IsActive)
                .OrderBy(v => v.DisplayOrder).ThenBy(v => v.Id)
                .Select(v => new WebsiteVariantResponse { Id = v.Id, VariantName = v.VariantName, Description = v.Description })
                .ToList()
        };

        // Trimmed slug (lowercase), or null when empty
        public static string? NormalizeSlug(string? slug) => string.IsNullOrWhiteSpace(slug) ? null : slug.Trim().ToLowerInvariant();

        // Error message, or null when the content can be saved
        public static string? Validate(ServiceWebsiteDto website)
        {
            var slug = NormalizeSlug(website.Slug);
            if (website.Show && slug == null) return ErrorConstants.ServiceMessage.WebsiteSlugRequired;
            if (slug != null && !SlugPattern.IsMatch(slug)) return ErrorConstants.ServiceMessage.WebsiteSlugInvalid;
            if (website.Benefits.Any(b => string.IsNullOrWhiteSpace(b.Title)) || website.Steps.Any(s => string.IsNullOrWhiteSpace(s.Title)))
                return ErrorConstants.ServiceMessage.WebsiteContentInvalid;
            return null;
        }

        public static void Apply(Service service, ServiceWebsiteDto website)
        {
            service.ShowOnWebsite = website.Show;
            service.Slug = NormalizeSlug(website.Slug);
            service.WebsiteOrder = website.Order;
            service.ImageUrl = Clean(website.ImageUrl);
            service.WebsiteDetails = Clean(website.Details);
            service.WebsiteBenefits = Write(website.Benefits.Select(b => new WebsiteBenefitDto
            {
                Icon = Clean(b.Icon),
                Title = b.Title.Trim(),
                Description = Clean(b.Description)
            }).ToList());
            service.WebsiteSteps = Write(website.Steps.Select(s => new WebsiteStepDto { Icon = Clean(s.Icon), Title = s.Title.Trim() }).ToList());
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static List<T> Read<T>(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<T>();
            try
            {
                return JsonSerializer.Deserialize<List<T>>(json, Json) ?? new List<T>();
            }
            catch (JsonException)
            {
                return new List<T>();
            }
        }

        private static string? Write<T>(List<T> items) => items.Count == 0 ? null : JsonSerializer.Serialize(items, Json);
    }
}
