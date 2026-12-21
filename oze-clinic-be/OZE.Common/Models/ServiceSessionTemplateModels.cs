namespace OZE.Common.Models
{
    // One session of a service's treatment template: what is done and the share of the service's cost collected then.
    // When the doctor plans the service, its sessions are filled in from the template; the doctor can still change them.
    public class ServiceSessionTemplateItemDto
    {
        public string Content { get; set; } = string.Empty;
        // Whole percent of the service line's cost; the sessions of a template add up to 100
        public int Percent { get; set; }
    }

    // PUT api/Services/{id}/session-template. An empty list removes the template.
    public class SaveServiceSessionTemplateRequest
    {
        public List<ServiceSessionTemplateItemDto> Sessions { get; set; } = new();
    }
}
