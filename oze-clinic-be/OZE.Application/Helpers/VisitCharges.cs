using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // What a walk-in visit charges besides imaging and minor surgery. An invoice opened during the visit (exam fee at
    // check-in, imaging, minor surgery) has only those lines; the other booked services (not a plan session done in the
    // visit) join it once the visit is over.
    public static class VisitCharges
    {
        // An invoice opened during the visit for the exam fee, an imaging order or the minor surgery
        public static bool OpenedDuringVisit(Invoice invoice) =>
            invoice.Items.Any(i => i.ImagingRequestId != null || i.MinorSurgeryProcedureId != null)
            || ExamFee.IsExamFeeInvoice(invoice)
            || invoice.Notes == CashierConstants.MinorSurgeryInvoiceNote;

        // Booked services of the visit that are charged: not a plan session done in it, and on a visit booked for a plan
        // session the exam fee only when the doctor chose to collect it (examCode: the general exam's service code)
        public static IEnumerable<AppointmentServiceItem> ChargedBookedLines(Appointment appointment, ISet<int>? sessionServiceIds, string? examCode)
        {
            var done = sessionServiceIds ?? new HashSet<int>();
            return appointment.ServiceItems.Where(s => !done.Contains(s.ServiceId) && !IsWaivedExamFee(appointment, s, examCode));
        }

        // The exam line of a visit for a plan session the doctor did not charge
        public static bool IsWaivedExamFee(Appointment appointment, AppointmentServiceItem item, string? examCode) =>
            appointment.TreatmentPlanStageId.HasValue
            && !appointment.ChargeExamFee
            && !string.IsNullOrEmpty(examCode)
            && item.Service?.ServiceCode == examCode;

        // Booked services of the visit not on an invoice that was opened during the visit. Empty for any other invoice,
        // whose lines are the ones it was made with.
        public static List<AppointmentServiceItem> MissingBookedLines(Appointment appointment, Invoice invoice, ISet<int>? sessionServiceIds, string? examCode)
        {
            if (!OpenedDuringVisit(invoice))
            {
                return new List<AppointmentServiceItem>();
            }

            var onInvoice = invoice.Items
                .Where(i => i.ImagingRequestId == null && i.MinorSurgeryProcedureId == null && i.ServiceId.HasValue)
                .Select(i => i.ServiceId!.Value)
                .ToHashSet();
            return ChargedBookedLines(appointment, sessionServiceIds, examCode)
                .Where(s => !onInvoice.Contains(s.ServiceId))
                .OrderBy(s => s.Id)
                .ToList();
        }
    }
}
