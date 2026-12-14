namespace OZE.Common.Models
{
    // Sent by the site's confirm page with the values of the link in the email
    public class ConfirmEmailChangeRequest
    {
        public string? UserId { get; set; }
        public string? Email { get; set; }
        public string? Code { get; set; }
    }
}
