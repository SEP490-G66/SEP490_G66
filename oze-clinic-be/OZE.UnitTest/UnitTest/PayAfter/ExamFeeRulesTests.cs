using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.PayAfter
{
    // When the exam fee counts as paid (the patient then enters the doctor's queue)
    public class ExamFeeRulesTests
    {
        private static Invoice Visit(decimal paid, params (decimal Amount, long? ImagingRequestId)[] lines) => new()
        {
            Notes = CashierConstants.ExamFeeInvoiceNote,
            Items = lines.Select(l => new InvoiceItem { Amount = l.Amount, ImagingRequestId = l.ImagingRequestId }).ToList(),
            Payments = paid > 0 ? new List<Payment> { new() { Amount = paid, PaymentStatus = PaymentConstants.Confirmed } } : new List<Payment>()
        };

#if !REPORT_TESTS
        [Fact]
        public void PartPaid_IsNotPaid()
        {
            ExamFee.IsPaid(Visit(100000m, (150000m, null))).Should().BeFalse();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void FullyPaid_IsPaid()
        {
            ExamFee.IsPaid(Visit(150000m, (150000m, null))).Should().BeTrue();
        }
#endif

#if !REPORT_TESTS
        // Films ordered later do not make a paid exam fee unpaid again
        [Fact]
        public void ImagingLinesAdded_DoNotCountForTheExamFee()
        {
            ExamFee.IsPaid(Visit(150000m, (150000m, null), (750000m, 9))).Should().BeTrue();
        }
#endif

#if !REPORT_TESTS
        // A money transfer not confirmed yet does not pay it
        [Fact]
        public void PendingTransfer_IsNotPaid()
        {
            var invoice = Visit(0m, (150000m, null));
            invoice.Payments.Add(new Payment { Amount = 150000m, PaymentStatus = PaymentConstants.Pending });

            ExamFee.IsPaid(invoice).Should().BeFalse();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void LineOf_ShouldSkipATreatmentSession()
        {
            var appointment = new Appointment
            {
                TreatmentPlanStageId = 5,
                ServiceItems = new List<AppointmentServiceItem> { new() { ServiceId = 1, PriceAtBooking = 150000m } }
            };

            ExamFee.LineOf(appointment, 1).Should().BeNull();
        }
#endif
    }
}
