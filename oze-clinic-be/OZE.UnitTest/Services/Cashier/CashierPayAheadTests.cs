using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Thu tiền: sessions not done yet may be paid ahead (the whole plan at once), the plan part only, never twice with
    // the deposit; what is due now stays as it was
    [Trait("Tab", "Cashier-Payments")]
    public class CashierPayAheadTests
    {
        private static CashierPeriodData Period(long id, int seq, decimal amount, bool finished, bool prepay = false) => new()
        {
            Id = id,
            Seq = seq,
            Date = new DateOnly(2026, 12, seq),
            PlanAmount = amount,
            Finished = finished,
            PrepayRequired = prepay
        };

        private static CashierPlanData Plan(string? option, params CashierPeriodData[] periods) => new()
        {
            Id = 1,
            PatientId = 1,
            Name = "Niềng răng",
            PlanPrice = periods.Sum(p => p.PlanAmount),
            Option = option,
            DepositRate = option == CashierConstants.Option.Deposit ? 0.3m : null,
            Periods = periods.ToList()
        };

        private static CashierAccountResponse Account(CashierPlanData plan, params CashierReceiptData[] receipts)
        {
            var account = new CashierAccountResponse { Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" } };
            account.Plans.Add(plan);
            account.Receipts.AddRange(receipts);
            return account;
        }

        private static CashierReceiptData Paid(string kind, decimal amount, long? periodId = null) => new()
        {
            Id = "PT-1",
            PatientId = 1,
            Status = CashierConstants.ReceiptStatus.Confirmed,
            Lines = { new CashierReceiptLineData { Kind = kind, PlanId = 1, PeriodId = periodId, Amount = amount } }
        };

        private static CreateReceiptLineRequest Line(string kind, decimal amount, long? periodId = null) =>
            new() { Kind = kind, PlanId = 1, PeriodId = periodId, Amount = amount };

        private static CashierCalculator.PlanView View(CashierAccountResponse account) =>
            CashierCalculator.ComputePlan(account.Plans[0], CashierCalculator.LinesOf(account.Receipts));

        [Fact]
        public void SessionNotDone_MayBePaidAhead_PlanStillAsksOnlyWhatIsDue()
        {
            var account = Account(Plan(null, Period(11, 1, 1_000_000m, true), Period(12, 2, 2_000_000m, false)),
                Paid(CashierConstants.LineKind.Period, 1_000_000m, 11));

            var view = View(account);
            var ahead = view.Periods.Single(p => p.Period.Id == 12);

            ahead.Collectable.Should().BeTrue();
            ahead.Ceiling.Should().Be(2_000_000m);
            ahead.Status.Should().Be(CashierConstants.PeriodStatus.NotYet);
            view.CurrentDue.Should().Be(0m);
            view.Action.Should().Be(CashierConstants.Action.View);
            CashierCalculator.ReceiptError(account, new[] { Line(CashierConstants.LineKind.Period, 2_000_000m, 12) }).Should().BeNull();
        }

        [Fact]
        public void WholePlanAtOnce_EverySessionTogether()
        {
            var account = Account(Plan(null, Period(11, 1, 1_000_000m, true), Period(12, 2, 2_000_000m, false), Period(13, 3, 3_000_000m, false)));

            CashierCalculator.ReceiptError(account, new[]
            {
                Line(CashierConstants.LineKind.Period, 1_000_000m, 11),
                Line(CashierConstants.LineKind.Period, 2_000_000m, 12),
                Line(CashierConstants.LineKind.Period, 3_000_000m, 13)
            }).Should().BeNull();
            CashierCalculator.ReceiptError(account, new[] { Line(CashierConstants.LineKind.Period, 3_000_001m, 13) })
                .Should().Be(ErrorConstants.CashierMessage.OverCeiling);
        }

        [Fact]
        public void Deposit_PaidPart_LowersTheSessionsAhead()
        {
            var account = Account(Plan(CashierConstants.Option.Deposit, Period(11, 1, 30_000_000m, false)),
                Paid(CashierConstants.LineKind.Deposit, 900_000m));

            View(account).Periods[0].Ceiling.Should().Be(29_100_000m);
        }

        [Fact]
        public void Deposit_AndSessionAhead_NeverMoreThanThePlan()
        {
            var account = Account(Plan(CashierConstants.Option.Deposit, Period(11, 1, 30_000_000m, false)));

            CashierCalculator.ReceiptError(account, new[]
            {
                Line(CashierConstants.LineKind.Deposit, 9_000_000m),
                Line(CashierConstants.LineKind.Period, 30_000_000m, 11)
            }).Should().Be(ErrorConstants.CashierMessage.OverCeiling);
            CashierCalculator.ReceiptError(account, new[]
            {
                Line(CashierConstants.LineKind.Deposit, 9_000_000m),
                Line(CashierConstants.LineKind.Period, 21_000_000m, 11)
            }).Should().BeNull();
        }

        [Fact]
        public void NextStagedSession_KeepsItsWholePlanPart()
        {
            var account = Account(Plan(CashierConstants.Option.Deposit, Period(11, 1, 10_000_000m, false, prepay: true)),
                Paid(CashierConstants.LineKind.Deposit, 3_000_000m));

            View(account).Periods[0].Ceiling.Should().Be(10_000_000m);
        }

        [Fact]
        public void FullPlan_SessionAhead_GoesThroughThuToanBo()
        {
            var account = Account(Plan(CashierConstants.Option.Full, Period(11, 1, 5_000_000m, false)));

            View(account).Periods[0].Collectable.Should().BeFalse();
        }
    }
}
