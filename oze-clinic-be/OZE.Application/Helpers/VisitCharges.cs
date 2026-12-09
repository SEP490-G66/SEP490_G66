using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // What a walk-in visit charges besides imaging. An invoice opened during the visit (exam fee at check-in, imaging)
    // has only those lines; the other booked services (not a plan session done in the visit) join it once the visit is over.
    public static class VisitCharges
    {
        // Booked services of the visit not on an invoice that was opened for imaging. Empty for any other invoice, whose
        // lines are the ones it was made with.
        public static List<AppointmentServiceItem> MissingBookedLines(Appointment appointment, Invoice invoice, ISet<int>? sessionServiceIds)
        {
            if (!invoice.Items.Any(i => i.ImagingRequestId != null) && !ExamFee.IsExamFeeInvoice(invoice))
            {
                return new List<AppointmentServiceItem>();
            }

            var done = sessionServiceIds ?? new HashSet<int>();
            var onInvoice = invoice.Items
                .Where(i => i.ImagingRequestId == null && i.ServiceId.HasValue)
                .Select(i => i.ServiceId!.Value)
                .ToHashSet();
            return appointment.ServiceItems
                .Where(s => !done.Contains(s.ServiceId) && !onInvoice.Contains(s.ServiceId))
                .OrderBy(s => s.Id)
                .ToList();
        }
    }
}
