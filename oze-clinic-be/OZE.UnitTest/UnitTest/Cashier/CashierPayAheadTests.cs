using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Thu tiền: a session not done yet may be paid ahead (the patient pays the whole plan at once), its planned price;
    // it is never owed, so the Thanh toán status and Công nợ stay on what is due
    [Trait("Tab", "Cashier-Payments")]
    public class CashierPayAheadTests
    {
        private static CashierPeriodData Period(long id, int seq, decimal amount, bool finished) => new()
        {
            Id = id,
            Seq = seq,
            Date = new DateOnly(2026, 12, seq),
            PlanAmount = amount,
            Finished = finished
        };

        private static CashierAccountResponse Account(CashierPlanData plan, params CashierReceiptData[] receipts)
        {
            var account = new CashierAccountResponse { Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" } };
            account.Plans.Add(plan);
            account.Receipts.AddRange(receipts);
            return account;
        }

        private static CashierPlanData Plan(params CashierPeriodData[] periods) => new()
        {
            Id = 1,
            PatientId = 1,
            Name = "Niềng răng",
            PlanPrice = periods.Sum(p => p.PlanAmount),
            Periods = periods.ToList()
        };

        private static CashierReceiptData Receipt(string status, string kind, decimal amount, long? periodId = null) => new()
        {
            Id = "PT-1",
            PatientId = 1,
            Status = status,
            Lines = { new CashierReceiptLineData { Kind = kind, PlanId = 1, PeriodId = periodId, Amount = amount } }
        };

        private static CashierReceiptData Paid(decimal amount, long periodId) =>
            Receipt(CashierConstants.ReceiptStatus.Confirmed, CashierConstants.LineKind.Period, amount, periodId);

        private static CreateReceiptLineRequest Line(decimal amount, long periodId) =>
            new() { Kind = CashierConstants.LineKind.Period, PlanId = 1, PeriodId = periodId, Amount = amount };

        private static CashierCalculator.PlanView View(CashierAccountResponse account) =>
            CashierCalculator.ComputePlan(account.Plans[0], CashierCalculator.LinesOf(account.Receipts));

#if !REPORT_TESTS
        [Fact]
        public void SessionNotDone_MayBePaidAhead_ButIsNotOwed()
        {
            var account = Account(Plan(Period(11, 1, 1_000_000m, true), Period(12, 2, 2_000_000m, false)), Paid(1_000_000m, 11));

            var view = View(account);
            var ahead = view.Periods.Single(p => p.Period.Id == 12);

            ahead.Ahead.Should().BeTrue();
            ahead.Collectable.Should().BeTrue();
            ahead.Ceiling.Should().Be(2_000_000m);
            ahead.Due.Should().Be(0m);
            ahead.Status.Should().Be(CashierConstants.PeriodStatus.NotYet);
            view.CurrentDue.Should().Be(0m);
            view.CurrentDueHeld.Should().Be(0m);
            view.Action.Should().Be(CashierConstants.Action.View);
            CashierCalculator.ReceiptError(account, new[] { Line(2_000_000m, 12) }).Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void WholePlanAtOnce_EverySessionTogether_NeverMoreThanEach()
        {
            var account = Account(Plan(Period(11, 1, 1_000_000m, true), Period(12, 2, 2_000_000m, false), Period(13, 3, 3_000_000m, false)));

            CashierCalculator.ReceiptError(account, new[] { Line(1_000_000m, 11), Line(2_000_000m, 12), Line(3_000_000m, 13) }).Should().BeNull();
            CashierCalculator.ReceiptError(account, new[] { Line(3_000_001m, 13) }).Should().Be(ErrorConstants.CashierMessage.OverCeiling);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PaidAhead_SessionShowsPaid_AndNothingIsLeftToTake()
        {
            var account = Account(Plan(Period(11, 1, 2_000_000m, false)), Paid(2_000_000m, 11));

            var period = View(account).Periods[0];

            period.Status.Should().Be(CashierConstants.PeriodStatus.Paid);
            period.Collectable.Should().BeFalse();
            CashierCalculator.ReceiptError(account, new[] { Line(1m, 11) }).Should().Be(ErrorConstants.CashierMessage.NotCollectable);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void TransferWaiting_OnASessionAhead_HoldsItsCeiling()
        {
            var account = Account(Plan(Period(11, 1, 2_000_000m, false)),
                Receipt(CashierConstants.ReceiptStatus.Pending, CashierConstants.LineKind.Period, 500_000m, 11));

            View(account).Periods[0].Ceiling.Should().Be(1_500_000m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PlanMoneyNotUsedYet_LowersTheSessionsAhead_BySeq()
        {
            var account = Account(Plan(Period(11, 1, 1_000_000m, false), Period(12, 2, 2_000_000m, false)),
                Receipt(CashierConstants.ReceiptStatus.Confirmed, CashierConstants.LineKind.Plan, 1_500_000m));

            var periods = View(account).Periods;

            periods[0].Ceiling.Should().Be(0m);
            periods[1].Ceiling.Should().Be(1_500_000m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void OnlyAheadLeft_PatientIsSettled_AndOwesNothing()
        {
            var account = Account(Plan(Period(11, 1, 1_000_000m, true), Period(12, 2, 2_000_000m, false)), Paid(1_000_000m, 11));

            var view = CashierCalculator.ComputePatient(account, new DateOnly(2026, 12, 13));

            view.Owed.Should().Be(0m);
            view.OwedHeld.Should().Be(0m);
            view.Statuses[0].Should().Be(CashierConstants.PatientStatus.Settled);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PaidAhead_SessionCheaperThanPlanned_GivesTheRestBack()
        {
            var finished = Period(11, 1, 1_600_000m, true);
            var account = Account(Plan(finished), Paid(2_000_000m, 11));

            var view = View(account);

            view.CurrentDue.Should().Be(0m);
            view.Refundable.Should().Be(400_000m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PaidAhead_SessionDearerThanPlanned_TheRestIsDue()
        {
            var account = Account(Plan(Period(11, 1, 2_500_000m, true)), Paid(2_000_000m, 11));

            var period = View(account).Periods[0];

            period.Ahead.Should().BeFalse();
            period.Due.Should().Be(500_000m);
            period.Status.Should().Be(CashierConstants.PeriodStatus.Partial);
        }
#endif
    }
}
