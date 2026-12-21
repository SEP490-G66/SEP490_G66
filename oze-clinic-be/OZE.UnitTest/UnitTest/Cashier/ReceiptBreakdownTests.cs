using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Receipt detail: one row per item the patient paid for, with its own amount
    [Trait("Tab", "OZ-TT-RECEIPT-ITEMS")]
    public class ReceiptBreakdownTests
    {
        private static CashierAccountResponse Account(params CashierReceiptLineData[] lines) => new()
        {
            Visits = new List<CashierVisitData>
            {
                new()
                {
                    Id = 10, Amount = 350000m,
                    Services = new List<CashierVisitServiceData>
                    {
                        new() { Id = 1, Name = "Khám tổng quát & tư vấn", Amount = 150000m },
                        new() { Id = 2, Name = "Chụp X-quang quanh chóp", Amount = 200000m }
                    }
                },
                new()
                {
                    Id = 11, Amount = 200000m,
                    Services = new List<CashierVisitServiceData> { new() { Id = 3, Name = "Panorama", Amount = 200000m } }
                }
            },
            Plans = new List<CashierPlanData>
            {
                new()
                {
                    Id = 5, Name = "Cạo vôi và trám răng",
                    Periods = new List<CashierPeriodData>
                    {
                        new()
                        {
                            Id = 50, Seq = 1, Name = "Đợt 1", PlanAmount = 620000m, Finished = true,
                            Items = new List<CashierVisitServiceData>
                            {
                                new() { Name = "Lấy cao răng", Amount = 300000m },
                                new() { Name = "Hàn răng", Amount = 320000m }
                            }
                        },
                        new() { Id = 51, Seq = 2, Name = "Trám răng 36", PlanAmount = 400000m }
                    }
                }
            },
            Receipts = new List<CashierReceiptData> { new() { Id = "PT1", Lines = lines.ToList() } }
        };

        private static CashierReceiptLineData Visit(long visitId, decimal amount) =>
            new() { Kind = CashierConstants.LineKind.VisitService, VisitId = visitId, Amount = amount };

        private static CashierReceiptLineData Period(long periodId, decimal amount) =>
            new() { Kind = CashierConstants.LineKind.Period, PlanId = 5, PeriodId = periodId, Amount = amount };

#if !REPORT_TESTS
        // UTCID01 (N): two visits paid in full: every invoice line on its own row, not one row per visit
        [Fact]
        public void Fill_ShouldListEachVisitItem_WithItsAmount()
        {
            var account = Account(Visit(10, 350000m), Visit(11, 200000m));

            ReceiptBreakdown.Fill(account);

            var lines = account.Receipts[0].Lines;
            lines[0].Items.Select(i => (i.Name, i.Amount)).Should().Equal(("Khám tổng quát & tư vấn", 150000m), ("Chụp X-quang quanh chóp", 200000m));
            lines[1].Items.Select(i => (i.Name, i.Amount)).Should().Equal(("Panorama", 200000m));
            lines.Should().OnlyContain(l => !l.Partial);
            // The receipt total is unchanged: still the sum of the lines
            lines.Sum(l => l.Amount).Should().Be(550000m);
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (N): a treatment session lists the procedures the doctor did
        [Fact]
        public void Fill_ShouldListTheProceduresOfASession()
        {
            var account = Account(Period(50, 620000m));

            ReceiptBreakdown.Fill(account);

            account.Receipts[0].Lines[0].Items.Select(i => (i.Name, i.Amount)).Should().Equal(("Lấy cao răng", 300000m), ("Hàn răng", 320000m));
            account.Receipts[0].Lines[0].Partial.Should().BeFalse();
        }
#endif

#if !REPORT_TESTS
        // UTCID03 (N): a session without procedures recorded is one item, named after the session
        [Fact]
        public void Fill_ShouldShowTheSession_WhenNoProcedures()
        {
            var account = Account(Period(51, 400000m));

            ReceiptBreakdown.Fill(account);

            account.Receipts[0].Lines[0].Items.Select(i => (i.Name, i.Amount)).Should().Equal(("Trám răng 36", 400000m));
        }
#endif

#if !REPORT_TESTS
        // UTCID04 (N): part of an invoice paid: items at full price, the line marked partial (shown as "Đã thu lần này")
        [Fact]
        public void Fill_ShouldMarkPartialPayment()
        {
            var account = Account(Visit(10, 100000m));

            ReceiptBreakdown.Fill(account);

            var line = account.Receipts[0].Lines[0];
            line.Partial.Should().BeTrue();
            line.Items.Sum(i => i.Amount).Should().Be(350000m);
            line.Amount.Should().Be(100000m);
        }
#endif

#if !REPORT_TESTS
        // UTCID05 (B): a visit no longer in the account leaves the line without items (the page shows its own label)
        [Fact]
        public void Fill_ShouldLeaveUnknownVisitEmpty()
        {
            var account = Account(Visit(99, 100000m));

            ReceiptBreakdown.Fill(account);

            account.Receipts[0].Lines[0].Items.Should().BeEmpty();
            account.Receipts[0].Lines[0].Partial.Should().BeFalse();
        }
#endif

#if !REPORT_TESTS
        // UTCID06 (N): an older receipt on the plan as a whole is one item, the plan
        [Fact]
        public void Fill_ShouldShowThePlan_ForPlanLines()
        {
            var account = Account(new CashierReceiptLineData { Kind = CashierConstants.LineKind.Plan, PlanId = 5, Amount = 1000000m });

            ReceiptBreakdown.Fill(account);

            account.Receipts[0].Lines[0].Items.Select(i => (i.Name, i.Amount)).Should().Equal(("Cạo vôi và trám răng", 1000000m));
        }
#endif
    }
}
