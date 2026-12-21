using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Thu tiền by item: the receptionist ticks what was done in the visit (exam, X-ray, each procedure), each at its full
    // price; an item already paid or waiting for a transfer cannot be ticked again
    [Trait("Tab", "Cashier-Payments")]
    public class CashierItemsTests
    {
        private const string Visit = CashierConstants.LineKind.VisitService;
        private const string Period = CashierConstants.LineKind.Period;

        private static CashierAccountResponse Account(params CashierReceiptData[] receipts)
        {
            var account = new CashierAccountResponse { Patient = new CashierPatientInfo { Id = 1, Code = "BN1", Name = "A" } };
            account.Visits.Add(new CashierVisitData
            {
                Id = 10,
                PatientId = 1,
                AppointmentId = 10,
                StartAt = "2026-12-14T08:00",
                Amount = 350000,
                Services = new()
                {
                    new CashierVisitServiceData { Id = 1, Name = "Khám tổng quát & tư vấn", Amount = 150000 },
                    new CashierVisitServiceData { Id = 2, Name = "Panorama", Amount = 200000 }
                }
            });
            account.Plans.Add(new CashierPlanData
            {
                Id = 5,
                PatientId = 1,
                Name = "Phương án",
                Status = TreatmentPlanConstants.InProgress,
                PlanPrice = 300000,
                Periods = new()
                {
                    new CashierPeriodData
                    {
                        Id = 50, Seq = 1, AppointmentId = 10, Date = new DateOnly(2026, 12, 14), PlanAmount = 300000, Finished = true,
                        Items = new() { new CashierVisitServiceData { Id = 7, Name = "Lấy cao răng độ 1", Amount = 300000 } }
                    }
                }
            });
            account.Receipts.AddRange(receipts);
            return account;
        }

        private static CreateReceiptLineRequest Line(string kind, decimal amount, params long[] ids) => new()
        {
            Kind = kind,
            VisitId = kind == Visit ? 10 : null,
            PlanId = kind == Period ? 5 : null,
            PeriodId = kind == Period ? 50 : null,
            Amount = amount,
            ItemIds = ids.ToList()
        };

        private static CashierReceiptData Paid(string status, decimal amount, params long[] ids) => new()
        {
            Id = "PT-1",
            PatientId = 1,
            Status = status,
            Method = "CASH",
            Lines = new() { new CashierReceiptLineData { Kind = Visit, VisitId = 10, Amount = amount, ItemIds = ids.ToList() } }
        };

#if !REPORT_TESTS
        [Fact]
        public void ItemsError_ShouldAccept_SomeItemsOfTheVisitAtTheirPrices()
        {
            var error = CashierCalculator.ItemsError(Account(), new[] { Line(Visit, 150000, 1), Line(Period, 300000, 7) });

            error.Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void ItemsError_ShouldRefuse_AnAmountThatIsNotTheTotalOfTheItems()
        {
            var error = CashierCalculator.ItemsError(Account(), new[] { Line(Visit, 100000, 1) });

            error.Should().Be(ErrorConstants.CashierMessage.ItemAmountMismatch);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void ItemsError_ShouldRefuse_AnItemOfAnotherVisit()
        {
            var error = CashierCalculator.ItemsError(Account(), new[] { Line(Visit, 300000, 7) });

            error.Should().Be(ErrorConstants.CashierMessage.ItemNotOnLine);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData(CashierConstants.ReceiptStatus.Confirmed)]
        [InlineData(CashierConstants.ReceiptStatus.Pending)]
        public void ItemsError_ShouldRefuse_AnItemAlreadyPaidOrWaiting(string status)
        {
            var error = CashierCalculator.ItemsError(Account(Paid(status, 150000, 1)), new[] { Line(Visit, 150000, 1) });

            error.Should().Be(ErrorConstants.CashierMessage.ItemAlreadyPaid);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void ItemsError_ShouldAllow_AnItemOfAReceiptThatWasUndone()
        {
            var error = CashierCalculator.ItemsError(Account(Paid(CashierConstants.ReceiptStatus.Voided, 150000, 1)), new[] { Line(Visit, 150000, 1) });

            error.Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        // An older receipt paid 150.000 by amount only: it covers the first item (the exam), the X-ray is still due
        [Fact]
        public void ItemsError_ShouldCount_AnOlderReceiptPaidByAmountAgainstTheFirstItems()
        {
            var account = Account(Paid(CashierConstants.ReceiptStatus.Confirmed, 150000));

            CashierCalculator.ItemsError(account, new[] { Line(Visit, 150000, 1) }).Should().Be(ErrorConstants.CashierMessage.ItemAlreadyPaid);
            CashierCalculator.ItemsError(account, new[] { Line(Visit, 200000, 2) }).Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void PaidItemsJson_ShouldRoundTrip_TheIds()
        {
            var json = PaidItemsJson.Write(new long[] { 7, 2, 7 });

            json.Should().Be("[2,7]");
            PaidItemsJson.Read(json).Should().Equal(2, 7);
            PaidItemsJson.Write(Array.Empty<long>()).Should().BeNull();
            PaidItemsJson.Read("not json").Should().BeEmpty();
        }
#endif
    }
}
