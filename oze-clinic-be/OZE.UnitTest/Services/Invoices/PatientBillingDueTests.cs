using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Invoices
{
    // Lịch sử thanh toán / Chi tiết kế hoạch: the balance of a plan counts only the sessions already done, session by
    // session as at Thu tiền; sessions not done yet are listed apart and never owed
    [Trait("Tab", "Patient-Payments")]
    public class PatientBillingDueTests
    {
        private const string UserId = "user-1";
        private const long InvoiceId = 50;

        private readonly Mock<IInvoiceRepository> _invoices = new();
        private readonly Mock<IPatientRepository> _patients = new();
        private readonly Mock<ICashierRepository> _cashier = new();

        private static Invoice PlanInvoice(decimal paid, string status = InvoiceConstants.PartiallyPaid) => new()
        {
            Id = InvoiceId,
            InvoiceNumber = "INV-1",
            PatientId = 1,
            TreatmentPlanId = 1,
            TotalAmount = 3_000_000m,
            FinalAmount = 3_000_000m,
            PaidAmount = paid,
            PaymentStatus = status,
            TreatmentPlan = new TreatmentPlan
            {
                Id = 1,
                PatientId = 1,
                PlanName = "Trám răng",
                Stages =
                {
                    new TreatmentPlanStage { Id = 11, StageNumber = 1, EstimatedCost = 1_000_000m, StageStatus = TreatmentPlanConstants.StageStatus.Completed },
                    new TreatmentPlanStage { Id = 12, StageNumber = 2, EstimatedCost = 2_000_000m, StageStatus = TreatmentPlanConstants.StageStatus.Scheduled }
                }
            }
        };

        private static CashierReceiptData Paid(decimal amount, long periodId) => new()
        {
            Id = "PT-1",
            PatientId = 1,
            Status = CashierConstants.ReceiptStatus.Confirmed,
            Lines = { new CashierReceiptLineData { Kind = CashierConstants.LineKind.Period, PlanId = 1, PeriodId = periodId, Amount = amount } }
        };

        private PatientBillingService Service(Invoice invoice, params CashierReceiptData[] receipts)
        {
            var info = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" };
            var account = new CashierAccountResponse { Patient = info };
            account.Plans.Add(new CashierPlanData
            {
                Id = 1,
                PatientId = 1,
                Name = "Trám răng",
                InvoiceId = InvoiceId,
                PlanPrice = 3_000_000m,
                Periods =
                {
                    new CashierPeriodData { Id = 11, Seq = 1, PlanAmount = 1_000_000m, Finished = true },
                    new CashierPeriodData { Id = 12, Seq = 2, PlanAmount = 2_000_000m, Finished = false }
                }
            });
            account.Receipts.AddRange(receipts);

            _patients.Setup(r => r.GetByUserIdAsync(UserId)).ReturnsAsync(new Patient { Id = 1 });
            _invoices.Setup(r => r.GetPatientBillingAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new List<Invoice> { invoice });
            _cashier.Setup(r => r.GetPatientAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(info);
            _cashier.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CashierAccountResponse> { account });
            return new PatientBillingService(_invoices.Object, _patients.Object, _cashier.Object);
        }

        [Fact]
        public async Task SessionNotDone_IsNotOwed_AndIsListedApart()
        {
            var service = Service(PlanInvoice(400_000m), Paid(400_000m, 11));

            var detail = (await service.GetMyInvoiceDetailsAsync(UserId)).Single();

            detail.RemainingAmount.Should().Be(2_600_000m);
            detail.DueAmount.Should().Be(600_000m);
            detail.NotIncurredAmount.Should().Be(2_000_000m);
        }

        [Fact]
        public async Task PaidAhead_OnASessionNotDone_DoesNotPayTheDoneSession()
        {
            var service = Service(PlanInvoice(500_000m), Paid(500_000m, 12));

            var detail = (await service.GetMyInvoiceDetailsAsync(UserId)).Single();
            var account = (await service.GetMyAccountsAsync(UserId)).Single();

            detail.DueAmount.Should().Be(1_000_000m);
            account.DueAmount.Should().Be(1_000_000m);
        }

        [Fact]
        public async Task RefundedPlan_OwesNothing_AndPlansNothingMore()
        {
            var service = Service(PlanInvoice(400_000m, InvoiceConstants.PartiallyRefunded), Paid(400_000m, 11));

            var detail = (await service.GetMyInvoiceDetailsAsync(UserId)).Single();

            detail.DueAmount.Should().Be(0m);
            detail.NotIncurredAmount.Should().Be(0m);
        }
    }
}
