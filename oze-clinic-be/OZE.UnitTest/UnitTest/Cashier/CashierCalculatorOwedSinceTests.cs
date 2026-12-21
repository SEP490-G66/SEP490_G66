using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Công nợ: since when a plan, a walk-in visit and a patient owe confirmed money
    [Trait("Tab", "Cashier-Debts")]
    public class CashierCalculatorOwedSinceTests
    {
        private static readonly DateOnly Today = new(2026, 11, 23);

        private static CashierPeriodData Period(long id, int seq, DateOnly date, decimal amount, bool finished, decimal extra = 0m) => new()
        {
            Id = id,
            Seq = seq,
            Date = date,
            PlanAmount = amount,
            ExtraAmount = extra,
            Finished = finished
        };

        private static CashierPlanData Plan(params CashierPeriodData[] periods) => new()
        {
            Id = 1,
            PatientId = 1,
            Name = "Kế hoạch",
            PlanPrice = periods.Sum(p => p.PlanAmount),
            Periods = periods.ToList()
        };

        private static CashierCalculator.Line Line(string kind, decimal amount, string status = CashierConstants.ReceiptStatus.Confirmed, long? periodId = null, long? visitId = null) =>
            new(kind, kind == CashierConstants.LineKind.VisitService ? null : 1, periodId, visitId, amount, status);

        private static CashierVisitData Visit(long id, DateOnly date, decimal amount) => new()
        {
            Id = id,
            PatientId = 1,
            AppointmentId = id,
            StartAt = date.ToString("yyyy-MM-dd") + "T09:00",
            Amount = amount
        };

#if !REPORT_TESTS
        [Fact]
        public void Periods_EarliestFinishedSessionStillOwing()
        {
            var plan = Plan(
                Period(11, 1, new DateOnly(2026, 10, 5), 1_000_000m, true),
                Period(12, 2, new DateOnly(2026, 10, 20), 1_000_000m, true),
                Period(13, 3, new DateOnly(2026, 12, 1), 1_000_000m, false));
            var lines = new List<CashierCalculator.Line> { Line(CashierConstants.LineKind.Period, 1_000_000m, periodId: 11) };

            var view = CashierCalculator.ComputePlan(plan, lines);

            view.CurrentDue.Should().Be(1_000_000m);
            view.OwedSince.Should().Be(new DateOnly(2026, 10, 20));
        }
#endif

#if !REPORT_TESTS
        // Paid after the work: a session not done yet owes nothing and cannot take money
        [Fact]
        public void SessionNotDone_OwesNothing_ButMayBePaidAhead()
        {
            var plan = Plan(Period(11, 1, new DateOnly(2026, 12, 10), 2_000_000m, false));

            var view = CashierCalculator.ComputePlan(plan, new List<CashierCalculator.Line>());

            view.CurrentDue.Should().Be(0m);
            view.OwedSince.Should().BeNull();
            view.CurrentDueHeld.Should().Be(0m);
            view.Periods.Single().Ahead.Should().BeTrue();
            view.Periods.Single().Collectable.Should().BeTrue();
            view.Periods.Single().Status.Should().Be(CashierConstants.PeriodStatus.NotYet);
            view.Action.Should().Be(CashierConstants.Action.View);
        }
#endif

#if !REPORT_TESTS
        // A done session is billed by its estimate plus phát sinh
        [Fact]
        public void SessionDone_IsBilledByItsEstimatePlusExtra()
        {
            var plan = Plan(Period(11, 1, new DateOnly(2026, 11, 15), 2_000_000m, true, extra: 300_000m));

            var view = CashierCalculator.ComputePlan(plan, new List<CashierCalculator.Line>());

            view.CurrentDue.Should().Be(2_300_000m);
            view.Periods.Single().Collectable.Should().BeTrue();
            view.Action.Should().Be(CashierConstants.Action.Collect);
        }
#endif

#if !REPORT_TESTS
        // Money taken on the plan as a whole (older receipts) covers the sessions done, in order; what is left once
        // every session is done is given back
        [Fact]
        public void PlanMoney_CoversDoneSessions_ThenIsRefundable()
        {
            var plan = Plan(
                Period(11, 1, new DateOnly(2026, 11, 5), 2_000_000m, true),
                Period(12, 2, new DateOnly(2026, 11, 10), 1_000_000m, true));
            var lines = new List<CashierCalculator.Line> { Line(CashierConstants.LineKind.Plan, 3_500_000m) };

            var view = CashierCalculator.ComputePlan(plan, lines);

            view.CurrentDue.Should().Be(0m);
            view.Refundable.Should().Be(500_000m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PlanMoney_IsNotUsedForASessionNotDone()
        {
            var plan = Plan(
                Period(11, 1, new DateOnly(2026, 11, 5), 2_000_000m, true),
                Period(12, 2, new DateOnly(2026, 12, 10), 4_000_000m, false));
            var lines = new List<CashierCalculator.Line> { Line(CashierConstants.LineKind.Plan, 3_000_000m) };

            var view = CashierCalculator.ComputePlan(plan, lines);

            view.CurrentDue.Should().Be(0m);
            view.Refundable.Should().Be(0m);
            view.Periods[1].Due.Should().Be(0m);
        }
#endif

#if !REPORT_TESTS
        // A receipt line for a session not done yet is refused
        [Fact]
        public void ReceiptError_TakesASessionNotDoneAhead_ButNoPlanLine()
        {
            var account = new CashierAccountResponse
            {
                Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" },
                Plans = { Plan(Period(11, 1, new DateOnly(2026, 12, 10), 2_000_000m, false)) }
            };

            CashierCalculator.ReceiptError(account, new List<CreateReceiptLineRequest>
            {
                new() { Kind = CashierConstants.LineKind.Period, PlanId = 1, PeriodId = 11, Amount = 2_000_000m }
            }).Should().BeNull();
            CashierCalculator.ReceiptError(account, new List<CreateReceiptLineRequest>
            {
                new() { Kind = CashierConstants.LineKind.Plan, PlanId = 1, Amount = 2_000_000m }
            }).Should().Be(ErrorConstants.CashierMessage.KindInvalid);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void Visit_OwesFromItsDate_UntilPaid_PendingDoesNotCount()
        {
            var visit = Visit(7, new DateOnly(2026, 11, 17), 650_000m);
            var pending = new List<CashierCalculator.Line> { Line(CashierConstants.LineKind.VisitService, 650_000m, CashierConstants.ReceiptStatus.Pending, visitId: 7) };
            var paid = new List<CashierCalculator.Line> { Line(CashierConstants.LineKind.VisitService, 650_000m, visitId: 7) };

            CashierCalculator.ComputeVisit(visit, pending).OwedSince.Should().Be(new DateOnly(2026, 11, 17));
            CashierCalculator.ComputeVisit(visit, paid).OwedSince.Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void Patient_TakesTheEarliestDate()
        {
            var account = new CashierAccountResponse
            {
                Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" },
                Plans = { Plan(Period(11, 1, new DateOnly(2026, 11, 10), 1_000_000m, true)) },
                Visits = { Visit(7, new DateOnly(2026, 11, 3), 200_000m), Visit(8, new DateOnly(2026, 10, 1), 100_000m) },
                Receipts =
                {
                    new CashierReceiptData
                    {
                        Id = "PT-1",
                        Status = CashierConstants.ReceiptStatus.Confirmed,
                        Lines = { new CashierReceiptLineData { Kind = CashierConstants.LineKind.VisitService, VisitId = 8, Amount = 100_000m } }
                    }
                }
            };

            var view = CashierCalculator.ComputePatient(account, Today);
            var item = CashierCalculator.ToDebtItem(account.Patient, view, Today);

            view.OwedSince.Should().Be(new DateOnly(2026, 11, 3));
            item.DebtDays.Should().Be(20);
        }
#endif
    }
}
