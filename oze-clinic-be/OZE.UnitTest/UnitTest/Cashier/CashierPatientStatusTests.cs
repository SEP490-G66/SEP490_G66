using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Thanh toán status, item by item: Chưa thu while an item due has no confirmed money, Đã thanh toán once each has
    // some (paid short too), Chờ xác nhận when only a transfer is left
    [Trait("Tab", "Cashier-Payments")]
    public class CashierPatientStatusTests
    {
        private static readonly DateOnly Today = new(2026, 12, 12);
        private const string Confirmed = CashierConstants.ReceiptStatus.Confirmed;
        private const string Pending = CashierConstants.ReceiptStatus.Pending;

        private static CashierPeriodData Period(long id, int seq, decimal amount, bool finished) => new()
        {
            Id = id,
            Seq = seq,
            Date = new DateOnly(2026, 12, seq),
            PlanAmount = amount,
            Finished = finished
        };

        private static CashierPlanData Plan(params CashierPeriodData[] periods) => new()
        {
            Id = 1,
            PatientId = 1,
            Name = "Niềng răng",
            PlanPrice = periods.Sum(p => p.PlanAmount),
            Periods = periods.ToList()
        };

        private static CashierVisitData Visit(long id, decimal amount) => new()
        {
            Id = id,
            PatientId = 1,
            AppointmentId = id,
            StartAt = "2026-12-10T09:00",
            Amount = amount
        };

        private static CashierReceiptData Receipt(string status, string kind, decimal amount, long? planId = null, long? periodId = null, long? visitId = null) => new()
        {
            Id = "PT-" + Guid.NewGuid().ToString("N")[..6],
            PatientId = 1,
            Status = status,
            Lines = { new CashierReceiptLineData { Kind = kind, PlanId = planId, PeriodId = periodId, VisitId = visitId, Amount = amount } }
        };

        private static string StatusOf(CashierPlanData? plan, CashierVisitData? visit, params CashierReceiptData[] receipts)
        {
            var account = new CashierAccountResponse { Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" } };
            if (plan != null) account.Plans.Add(plan);
            if (visit != null) account.Visits.Add(visit);
            account.Receipts.AddRange(receipts);
            var view = CashierCalculator.ComputePatient(account, Today);
            view.Statuses.Should().ContainSingle();
            return view.Statuses[0];
        }

#if !REPORT_TESTS
        [Fact]
        public void VisitNotPaid_IsOwed()
        {
            StatusOf(null, Visit(7, 500_000m)).Should().Be(CashierConstants.PatientStatus.Owed);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void VisitPaidShort_IsSettled()
        {
            StatusOf(null, Visit(7, 500_000m), Receipt(Confirmed, CashierConstants.LineKind.VisitService, 200_000m, visitId: 7))
                .Should().Be(CashierConstants.PatientStatus.Settled);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void VisitPaidInFull_IsSettled()
        {
            StatusOf(null, Visit(7, 500_000m), Receipt(Confirmed, CashierConstants.LineKind.VisitService, 500_000m, visitId: 7))
                .Should().Be(CashierConstants.PatientStatus.Settled);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void OnlyATransferLeftToConfirm_IsPending()
        {
            StatusOf(null, Visit(7, 500_000m), Receipt(Pending, CashierConstants.LineKind.VisitService, 500_000m, visitId: 7))
                .Should().Be(CashierConstants.PatientStatus.Pending);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void OneSessionPaidShort_AnotherNotPaid_IsOwed()
        {
            var plan = Plan(Period(11, 1, 1_000_000m, true), Period(12, 2, 1_000_000m, true));

            StatusOf(plan, null, Receipt(Confirmed, CashierConstants.LineKind.Period, 400_000m, planId: 1, periodId: 11))
                .Should().Be(CashierConstants.PatientStatus.Owed);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void SessionPaidShort_NextNotDoneYet_IsSettled()
        {
            var plan = Plan(Period(11, 1, 1_000_000m, true), Period(12, 2, 1_000_000m, false));

            StatusOf(plan, null, Receipt(Confirmed, CashierConstants.LineKind.Period, 400_000m, planId: 1, periodId: 11))
                .Should().Be(CashierConstants.PatientStatus.Settled);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void NothingDue_IsSettled()
        {
            var plan = Plan(Period(11, 1, 1_000_000m, false));

            StatusOf(plan, null).Should().Be(CashierConstants.PatientStatus.Settled);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void LastVisitAt_IsTheLatestFinishedSessionOrVisit_WithItsTime()
        {
            var session = Period(3, 11, 1_000_000m, true);
            session.Time = "14:30";
            var account = new CashierAccountResponse { Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" } };
            account.Plans.Add(Plan(session, Period(4, 12, 1_000_000m, false)));
            account.Visits.Add(Visit(7, 500_000m));

            var view = CashierCalculator.ComputePatient(account, Today);

            view.LastVisit.Should().Be(new DateOnly(2026, 12, 11));
            view.LastVisitAt.Should().Be("2026-12-11T14:30");
        }
#endif
    }
}
