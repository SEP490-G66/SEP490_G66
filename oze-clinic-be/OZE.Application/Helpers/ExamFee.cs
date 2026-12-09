using System.Security.Cryptography;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Helpers;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // Phí khám: a visit that is not a treatment plan session pays its exam line at the desk after check-in, and the
    // patient enters the doctor's queue once that money is confirmed. The invoice opened for it is the visit invoice:
    // imaging ordered during the visit joins it, and the other booked services join it once the visit is over.
    public static class ExamFee
    {
        // The exam line to pay before the visit; null for a plan session or an exam booked at 0 ₫
        public static AppointmentServiceItem? LineOf(Appointment appointment, int examServiceId) =>
            appointment.TreatmentPlanStageId.HasValue
                ? null
                : appointment.ServiceItems.FirstOrDefault(s => s.ServiceId == examServiceId && s.PriceAtBooking > 0);

        // An invoice opened at check-in for the exam fee
        public static bool IsExamFeeInvoice(Invoice invoice) => invoice.Notes == CashierConstants.ExamFeeInvoiceNote;

        // Confirmed money of the visit invoice covers the exam line (the first line of the invoice)
        public static bool IsPaid(Invoice invoice)
        {
            var fee = invoice.Items.Where(i => i.ImagingRequestId == null).Sum(i => i.Amount);
            return InvoiceMoneyHelper.GetConfirmedSum(invoice) >= fee;
        }

        // Opens the invoice of the exam fee at check-in. True when the patient must pay before entering the queue.
        public static async Task<bool> OpenAsync(
            ICashierRepository cashierRepository, Appointment appointment, Service exam, string? userId,
            CancellationToken cancellationToken = default)
        {
            var line = LineOf(appointment, exam.Id);
            if (line == null)
            {
                return false;
            }

            var existing = await cashierRepository.GetTrackedVisitInvoiceAsync(appointment.Id, cancellationToken);
            if (existing != null)
            {
                return !IsPaid(existing);
            }

            var now = ClinicClock.UtcNow;
            var invoice = new Invoice
            {
                InvoiceNumber = await NewInvoiceNumberAsync(cashierRepository, cancellationToken),
                PatientId = appointment.PatientId,
                AppointmentId = appointment.Id,
                TotalAmount = line.PriceAtBooking,
                FinalAmount = line.PriceAtBooking,
                PaymentStatus = InvoiceConstants.Unpaid,
                Notes = CashierConstants.ExamFeeInvoiceNote,
                CreatedAt = now,
                CreatedByUserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
                Items = new List<InvoiceItem>
                {
                    new()
                    {
                        ServiceId = line.ServiceId,
                        ServiceName = exam.ServiceName,
                        UnitPrice = line.PriceAtBooking,
                        Quantity = 1,
                        Amount = line.PriceAtBooking,
                        SortOrder = 0
                    }
                }
            };
            await cashierRepository.AddInvoiceAsync(invoice, cancellationToken);
            await cashierRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        // The visit no longer happens: an exam fee invoice with no payment at all is cancelled. Returns the money already
        // confirmed on the visit invoice, which the desk refunds (0 when nothing was paid).
        public static async Task<decimal> CloseUnpaidAsync(ICashierRepository? cashierRepository, long appointmentId, CancellationToken cancellationToken = default)
        {
            if (cashierRepository == null)
            {
                return 0m;
            }

            var invoice = await cashierRepository.GetTrackedVisitInvoiceAsync(appointmentId, cancellationToken);
            if (invoice == null)
            {
                return 0m;
            }

            var paid = InvoiceMoneyHelper.GetConfirmedSum(invoice);
            if (paid == 0m && invoice.Payments.Count == 0 && IsExamFeeInvoice(invoice))
            {
                var now = ClinicClock.UtcNow;
                invoice.PaymentStatus = InvoiceConstants.Cancelled;
                invoice.CancelledAt = now;
                invoice.UpdatedAt = now;
                await cashierRepository.SaveChangesAsync(cancellationToken);
            }
            return paid;
        }

        private static async Task<string> NewInvoiceNumberAsync(ICashierRepository cashierRepository, CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var number = $"{InvoiceConstants.NumberPrefix}-{ClinicClock.UtcDateTime:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
                if (!await cashierRepository.InvoiceNumberExistsAsync(number, cancellationToken))
                {
                    return number;
                }
            }
            throw new BadRequestException("Could not generate a unique invoice number. Please try again.");
        }
    }
}
