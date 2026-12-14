using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // What an invoice line of a booked service is called: the variant done ("Lấy cao răng", "Trám răng") rather than the
    // service group ("Nha khoa tổng quát"); the service name when the service was booked as a whole
    public static class InvoiceLineName
    {
        public static string Of(AppointmentServiceItem item) =>
            string.IsNullOrWhiteSpace(item.Variant?.VariantName) ? item.Service?.ServiceName ?? string.Empty : item.Variant!.VariantName.Trim();

        // The service group, kept as the line's description when the line is named after a variant
        public static string? DescriptionOf(AppointmentServiceItem item) =>
            string.IsNullOrWhiteSpace(item.Variant?.VariantName) ? null : item.Service?.ServiceName;
    }
}
