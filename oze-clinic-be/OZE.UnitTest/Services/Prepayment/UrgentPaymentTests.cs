using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.UnitTest.Services.Prepayment
{
    // Cần thu ngay on Thanh toán: who is at the desk now and which lines Thu tiền ticks
    public class UrgentPaymentTests
    {
        private static readonly DateOnly Today = new(2026, 11, 29);

        private static CashierAccountResponse Account(List<CashierVisitData>? visits = null, List<CashierPlanData>? plans = null) => new()
        {
            Patient = new CashierPatientInfo { Id = 1, Code = "BN001", Name = "Lan" },
            Visits = visits ?? new(),
            Plans = plans ?? new()
        };

        private static CashierVisitData Visit(long id, DateOnly date, decimal amount, bool finished, bool imaging = true) => new()
        {
            Id = id,
            HasImaging = imaging,
            AppointmentId = id,
            PatientId = 1,
            Finished = finished,
            StartAt = $"{date:yyyy-MM-dd}T09:00",
            Amount = amount,
            Services = new() { new CashierVisitServiceData { Id = 1, Name = "Panorama", Amount = amount } }
        };

        private static CashierPlanData Plan(params CashierPeriodData[] periods) => new()
        {
            Id = 7,
            PatientId = 1,
            Name = "Niềng răng",
            Status = TreatmentPlanConstants.InProgress,
            PlanPrice = periods.Sum(p => p.PlanAmount),
            Periods = periods.ToList()
        };

        private static CashierCalculator.UrgentView? Urgent(CashierAccountResponse account, params long[] waitingStageIds) =>
            CashierCalculator.Urgent(CashierCalculator.ComputePatient(account, Today), waitingStageIds.ToHashSet(), Today);

        // Imaging and the exam fee are paid after the visit: a visit still going on is not urgent
        [Fact]
        public void UnpaidImaging_InAVisitStillGoingOn_IsNotUrgent()
        {
            Urgent(Account(new() { Visit(10, Today, 650000m, finished: false) })).Should().BeNull();
        }

        [Fact]
        public void UnpaidExamFee_OfAVisitCheckedIn_IsNotUrgent()
        {
            Urgent(Account(new() { Visit(12, Today, 150000m, finished: false, imaging: false) })).Should().BeNull();
        }

        [Fact]
        public void SessionPaidStageByStage_WaitingAtDesk_IsUrgent_OnlyThatSession()
        {
            var plan = Plan(
                new CashierPeriodData { Id = 21, Seq = 1, PlanAmount = 1000000m, Date = Today, PrepayRequired = true },
                new CashierPeriodData { Id = 22, Seq = 2, PlanAmount = 1000000m, PrepayRequired = true });

            var urgent = Urgent(Account(plans: new() { plan }), 21);

            urgent.Should().NotBeNull();
            urgent!.Reasons.Should().Equal(CashierConstants.UrgentReason.Session);
            urgent.Keys.Should().Equal("period:21");
            urgent.Amount.Should().Be(1000000m);
        }

        [Fact]
        public void SessionPaidAfter_WaitingAtDesk_IsNotUrgent()
        {
            var plan = Plan(new CashierPeriodData { Id = 21, Seq = 1, PlanAmount = 1000000m, Date = Today });

            Urgent(Account(plans: new() { plan }), 21).Should().BeNull();
        }

        [Fact]
        public void DepositOfTheFirstSession_WaitingAtDesk_IsUrgent()
        {
            var plan = Plan(
                new CashierPeriodData { Id = 21, Seq = 1, PlanAmount = 2000000m, Date = Today },
                new CashierPeriodData { Id = 22, Seq = 2, PlanAmount = 3000000m });
            plan.Option = CashierConstants.Option.Deposit;
            plan.DepositAmount = 1500000m;

            var urgent = Urgent(Account(plans: new() { plan }), 21);

            urgent.Should().NotBeNull();
            urgent!.Reasons.Should().Equal(CashierConstants.UrgentReason.Deposit);
            urgent.Keys.Should().Equal("dep:7");
            urgent.Amount.Should().Be(1500000m);
        }

        [Fact]
        public void SessionNotAtDesk_IsNotUrgent()
        {
            var plan = Plan(new CashierPeriodData { Id = 21, Seq = 1, PlanAmount = 1000000m, Date = Today });

            Urgent(Account(plans: new() { plan })).Should().BeNull();
        }

        [Fact]
        public void VisitFinishedToday_WithMoneyLeft_IsUrgent()
        {
            var urgent = Urgent(Account(new() { Visit(11, Today, 300000m, finished: true) }));

            urgent!.Reasons.Should().Equal(CashierConstants.UrgentReason.Finished);
            urgent.Keys.Should().Equal("visit:11");
        }

        [Fact]
        public void OldDebt_IsNotUrgent()
        {
            Urgent(Account(new() { Visit(12, Today.AddDays(-11), 200000m, finished: true) })).Should().BeNull();
        }

        [Fact]
        public void PaidImaging_IsNotUrgent()
        {
            var account = Account(new() { Visit(10, Today, 650000m, finished: false) });
            account.Receipts.Add(new CashierReceiptData
            {
                Id = "PT-1",
                PatientId = 1,
                Method = "CASH",
                Status = CashierConstants.ReceiptStatus.Confirmed,
                Lines = new() { new CashierReceiptLineData { Kind = CashierConstants.LineKind.VisitService, VisitId = 10, Amount = 650000m } }
            });

            Urgent(account).Should().BeNull();
        }
    }
}
