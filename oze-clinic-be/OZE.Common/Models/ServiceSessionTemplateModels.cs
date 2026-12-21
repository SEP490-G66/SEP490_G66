using System.Text.Json.Serialization;

namespace OZE.Common.Models
{
    // One session of a treatment template (of a service without variants, or of a variant): what is done and the amount
    // collected then. When the doctor plans it, its sessions are filled in from the template; the doctor can still change them.
    public class ServiceSessionTemplateItemDto
    {
        public string Content { get; set; } = string.Empty;
        // Amount in đồng; the sessions of a template add up to the price of the service or variant
        public decimal Amount { get; set; }
        // Share of the price in percent, as templates were sent before amounts: when the sessions come with percents
        // and no amount, the amounts are worked out from them (see ServiceSessionTemplate.FromPercent)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Percent { get; set; }
    }

    // PUT api/Services/{id}/session-template and api/Services/{id}/variants/{variantId}/session-template. An empty list removes the template.
    public class SaveServiceSessionTemplateRequest
    {
        public List<ServiceSessionTemplateItemDto> Sessions { get; set; } = new();
    }
}
