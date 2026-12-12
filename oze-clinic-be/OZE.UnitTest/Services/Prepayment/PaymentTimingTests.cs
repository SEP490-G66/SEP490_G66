using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.UnitTest.Services.Prepayment
{
    // When a treatment session may be done, by how its service is paid: after (trả sau), deposit before the first
    // session (đặt cọc), or each session paid before it is done (trả theo giai đoạn)
    public class PaymentTimingTests
    {
        private const long PlanId = 7;

        private static CashierAccountResponse Account(CashierPlanData plan, params CashierReceiptLineData[] paid)
        {
            var account = new CashierAccountResponse
            {
                Patient = new CashierPatientInfo { Id = 1, Code = "BN001", Name = "Lan" },
                Plans = new() { plan }
            };
            if (paid.Length > 0)
            {
                account.Receipts.Add(new CashierReceiptData
                {
                    Id = "PT-1",
                    PatientId = 1,
                    Method = "CASH",
                    Status = CashierConstants.ReceiptStatus.Confirmed,
                    Lines = paid.ToList()
                });
            }
            return account;
        }

        private static CashierPlanData Plan(bool staged, string? option = null, decimal? deposit = null, bool firstDone = false) => new()
        {
            Id = PlanId,
            PatientId = 1,
            Name = "Kế hoạch",
            Status = TreatmentPlanConstants.InProgress,
            PlanPrice = 5000000m,
            Option = option,
            DepositAmount = deposit,
            Periods = new()
            {
                new CashierPeriodData { Id = 21, Seq = 1, PlanAmount = 2000000m, PrepayRequired = staged, Finished = firstDone },
                new CashierPeriodData { Id = 22, Seq = 2, PlanAmount = 3000000m, PrepayRequired = staged }
            }
        };

        private static CashierReceiptLineData PeriodLine(long periodId, decimal amount) =>
            new() { Kind = CashierConstants.LineKind.Period, PlanId = PlanId, PeriodId = periodId, Amount = amount };

        private static CashierReceiptLineData DepositLine(decimal amount) =>
            new() { Kind = CashierConstants.LineKind.Deposit, PlanId = PlanId, Amount = amount };

        // UTCID01 (N): paid after: the session is done without any money first
        [Fact]
        public void PaidAfter_SessionMayBeDone_WithNothingPaid()
        {
            CashierCalculator.CanDoSession(Account(Plan(staged: false)), PlanId, 21).Should().BeTrue();
        }

        // UTCID02 (A): paid stage by stage, nothing paid: held
        [Fact]
        public void Staged_SessionIsHeld_UntilItIsPaid()
        {
            CashierCalculator.CanDoSession(Account(Plan(staged: true)), PlanId, 21).Should().BeFalse();
        }

        // UTCID03 (N): paid stage by stage, the session paid in full: may be done
        [Fact]
        public void Staged_SessionMayBeDone_OnceItIsPaid()
        {
            CashierCalculator.CanDoSession(Account(Plan(staged: true), PeriodLine(21, 2000000m)), PlanId, 21).Should().BeTrue();
        }

        // UTCID04 (B): paid stage by stage, one đồng short: still held
        [Fact]
        public void Staged_SessionIsHeld_WhenPaidOneDongShort()
        {
            CashierCalculator.CanDoSession(Account(Plan(staged: true), PeriodLine(21, 1999999m)), PlanId, 21).Should().BeFalse();
        }

        // UTCID05 (A): a deposit not paid holds the first session
        [Fact]
        public void Deposit_FirstSessionIsHeld_UntilTheDepositIsPaid()
        {
            var plan = Plan(staged: false, CashierConstants.Option.Deposit, 1500000m);

            CashierCalculator.CanDoSession(Account(plan), PlanId, 21).Should().BeFalse();
            CashierCalculator.CanDoSession(Account(plan, DepositLine(1000000m)), PlanId, 21).Should().BeFalse();
        }

        // UTCID06 (N): the deposit paid: the first session may be done
        [Fact]
        public void Deposit_FirstSessionMayBeDone_OnceTheDepositIsPaid()
        {
            var plan = Plan(staged: false, CashierConstants.Option.Deposit, 1500000m);

            CashierCalculator.CanDoSession(Account(plan, DepositLine(1500000m)), PlanId, 21).Should().BeTrue();
        }

        // UTCID07 (N): after the first session, the next ones are paid after, deposit or not
        [Fact]
        public void Deposit_LaterSessionsArePaidAfter()
        {
            var plan = Plan(staged: false, CashierConstants.Option.Deposit, 1500000m, firstDone: true);

            CashierCalculator.CanDoSession(Account(plan), PlanId, 22).Should().BeTrue();
        }

        // UTCID08 (N): a session paid after is not asked for before it is done; one paid stage by stage is
        [Fact]
        public void NextSession_IsDue_OnlyWhenPaidStageByStage_OtherwiseMayBePaidAhead()
        {
            var after = CashierCalculator.ComputePlan(Plan(staged: false), new List<CashierCalculator.Line>());
            var staged = CashierCalculator.ComputePlan(Plan(staged: true), new List<CashierCalculator.Line>());

            after.Periods[0].Collectable.Should().BeTrue();
            after.Periods[0].Ahead.Should().BeTrue();
            after.Periods[0].Status.Should().Be(CashierConstants.PeriodStatus.NotYet);
            staged.Periods[0].Ahead.Should().BeFalse();
            staged.Periods[0].Collectable.Should().BeTrue();
            staged.Periods[0].Status.Should().Be(CashierConstants.PeriodStatus.Due);
        }
    }
}
