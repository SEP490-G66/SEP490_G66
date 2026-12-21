using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.PayAfter
{
    // A visit for a plan session: its exam fee is collected only when the doctor ticks it; any other visit always charges it
    [Trait("Tab", "OZ-PAY-08")]
    public class SessionExamFeeChoiceTests
    {
        private const string ExamCode = "DV001";
        private const int ExamServiceId = 1;
        private const int SessionServiceId = 7;

        private static Appointment Visit(long? stageId, bool charge, params (int ServiceId, string Code, decimal Price)[] lines) => new()
        {
            Id = 300,
            TreatmentPlanStageId = stageId,
            ChargeExamFee = charge,
            ServiceItems = lines.Select((l, i) => new AppointmentServiceItem
            {
                Id = i + 1,
                ServiceId = l.ServiceId,
                PriceAtBooking = l.Price,
                Service = new Service { Id = l.ServiceId, ServiceCode = l.Code, ServiceName = l.Code }
            }).ToList()
        };

        private static readonly (int, string, decimal) Exam = (ExamServiceId, ExamCode, 150000m);
        private static readonly (int, string, decimal) Session = (SessionServiceId, "DV020", 1500000m);

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC001: not ticked, the session visit charges nothing for the exam
        [Fact]
        public void PlanSessionVisit_NotTicked_LeavesTheExamFeeOut()
        {
            var visit = Visit(5, false, Exam, Session);

            var charged = VisitCharges.ChargedBookedLines(visit, new HashSet<int> { SessionServiceId }, ExamCode).ToList();

            charged.Should().BeEmpty();
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC002: ticked, the exam fee is collected
        [Fact]
        public void PlanSessionVisit_Ticked_ChargesTheExamFee()
        {
            var visit = Visit(5, true, Exam, Session);

            var charged = VisitCharges.ChargedBookedLines(visit, new HashSet<int> { SessionServiceId }, ExamCode).ToList();

            charged.Should().ContainSingle().Which.ServiceId.Should().Be(ExamServiceId);
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC003: a visit outside a plan always charges its exam fee
        [Fact]
        public void VisitOutsideAPlan_AlwaysChargesTheExamFee()
        {
            var visit = Visit(null, false, Exam);

            var charged = VisitCharges.ChargedBookedLines(visit, null, ExamCode).ToList();

            charged.Should().ContainSingle().Which.ServiceId.Should().Be(ExamServiceId);
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC004: films ordered during the session visit (invoice opened then) do not bring the
        // exam fee back when the doctor did not tick it
        [Fact]
        public void PlanSessionVisitWithImaging_NotTicked_AddsNoExamLine()
        {
            var visit = Visit(5, false, Exam, Session);
            var invoice = new Invoice { Items = new List<InvoiceItem> { new() { ImagingRequestId = 9, Amount = 200000m } } };

            var missing = VisitCharges.MissingBookedLines(visit, invoice, new HashSet<int> { SessionServiceId }, ExamCode);

            missing.Should().BeEmpty();
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC005: same visit, ticked: the exam line joins the imaging invoice at the end
        [Fact]
        public void PlanSessionVisitWithImaging_Ticked_AddsTheExamLine()
        {
            var visit = Visit(5, true, Exam, Session);
            var invoice = new Invoice { Items = new List<InvoiceItem> { new() { ImagingRequestId = 9, Amount = 200000m } } };

            var missing = VisitCharges.MissingBookedLines(visit, invoice, new HashSet<int> { SessionServiceId }, ExamCode);

            missing.Should().ContainSingle().Which.ServiceId.Should().Be(ExamServiceId);
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC006: a service picked when booking online is not charged for being booked; only the
        // exam fee is, what is done is charged through the treatment plan
        [Fact]
        public void BookedServiceNotDone_IsNotCharged()
        {
            var visit = Visit(null, false, Exam, (20, "DV030", 400000m));

            var charged = VisitCharges.ChargedBookedLines(visit, null, ExamCode).ToList();

            charged.Should().ContainSingle().Which.ServiceId.Should().Be(ExamServiceId);
        }
#endif

#if !REPORT_TESTS
        // OZ-PAY-08 SessionExamFee UTC007: an imaging invoice opened during the visit gets the exam line only, not the
        // other booked service
        [Fact]
        public void BookedServiceNotDone_DoesNotJoinTheImagingInvoice()
        {
            var visit = Visit(null, false, Exam, (20, "DV030", 400000m));
            var invoice = new Invoice { Items = new List<InvoiceItem> { new() { ImagingRequestId = 9, Amount = 200000m } } };

            var missing = VisitCharges.MissingBookedLines(visit, invoice, null, ExamCode);

            missing.Should().ContainSingle().Which.ServiceId.Should().Be(ExamServiceId);
        }
#endif
    }
}
