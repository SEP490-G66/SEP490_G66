using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // How a service is shown on the public website, set by the clinic manager on the service form
    public class ServiceWebsiteDto
    {
        public bool Show { get; set; }

        // Address of the page: /services/{slug}
        [MaxLength(100, ErrorMessage = "Slug cannot exceed 100 characters")]
        public string? Slug { get; set; }

        // Place in the website menu, smaller first
        [Range(0, 999, ErrorMessage = "Order must be between 0 and 999")]
        public int? Order { get; set; }

        // Path of the picture under the website (e.g. /images/services/nieng-rang.png)
        [MaxLength(500, ErrorMessage = "ImageUrl cannot exceed 500 characters")]
        public string? ImageUrl { get; set; }

        // Longer text under the description on the service page
        [MaxLength(2000, ErrorMessage = "Details cannot exceed 2000 characters")]
        public string? Details { get; set; }

        public List<WebsiteBenefitDto> Benefits { get; set; } = new();
        public List<WebsiteStepDto> Steps { get; set; } = new();
    }

    // One benefit card of the service page: icon name (of the website's icon set), title and text
    public class WebsiteBenefitDto
    {
        [MaxLength(50)]
        public string? Icon { get; set; }

        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Description { get; set; }
    }

    // One step of the treatment process on the service page
    public class WebsiteStepDto
    {
        [MaxLength(50)]
        public string? Icon { get; set; }

        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;
    }

    // A service as the public website shows it, with its active variants
    public class WebsiteServiceResponse
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string Slug { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public string? Details { get; set; }
        public List<WebsiteBenefitDto> Benefits { get; set; } = new();
        public List<WebsiteStepDto> Steps { get; set; } = new();
        public List<WebsiteVariantResponse> Variants { get; set; } = new();
    }

    public class WebsiteVariantResponse
    {
        public int Id { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public string? Description { get; set; }
    }
}
