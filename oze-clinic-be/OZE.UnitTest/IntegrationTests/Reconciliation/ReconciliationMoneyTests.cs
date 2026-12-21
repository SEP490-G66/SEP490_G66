using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Controllers;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;
using Xunit;

namespace OZE.UnitTest.IntegrationTests.Reconciliation
{
    // Đối soát cuối ngày on a real repository: refunded = money actually paid back that day, undone receipts are not money in
    public class ReconciliationMoneyTests : IDisposable
    {
        private readonly AppIdentityDbContext _dbContext;
        private readonly ReconciliationService _service;
        private static readonly DateOnly Day = new(2026, 11, 20);
        // 09:00 clinic time of Day
        private static readonly DateTimeOffset At = new(2026, 11, 20, 9, 0, 0, TimeSpan.FromHours(ClinicTimeConstants.UtcOffsetHours));

        public ReconciliationMoneyTests()
        {
            var options = new DbContextOptionsBuilder<AppIdentityDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            _dbContext = new AppIdentityDbContext(options);
            _service = new ReconciliationService(new CareRepository(_dbContext), new Mock<IAuditLogService>().Object);
        }

        public void Dispose() => _dbContext.Dispose();

        private static Payment NewPayment(long id, decimal amount, string status) => new()
        {
            Id = id,
            InvoiceId = 1,
            Amount = amount,
            PaymentMethod = PaymentConstants.Cash,
            PaymentStatus = status,
            PaidAt = At,
            CreatedAt = At
        };

        private static RefundAdjustmentRequest NewRefund(long id, decimal amount, decimal? workDone, string status, DateTimeOffset? processedAt) => new()
        {
            Id = id,
            InvoiceId = 1,
            RequestType = PaymentConstants.RefundRequestType.Refund,
            Amount = amount,
            WorkDoneAmount = workDone,
            Reason = "test",
            Status = status,
            RequestedByUserId = "u1",
            ProcessedAt = processedAt,
            CreatedAt = At
        };

        private async Task SeedAsync()
        {
            _dbContext.Patients.Add(new Patient { Id = 1, UserId = "p1", PatientCode = "BN-1", FullName = "Nguyễn Văn A", CreatedAt = At });
            _dbContext.Invoices.Add(new Invoice
            {
                Id = 1, InvoiceNumber = "INV-1", PatientId = 1, TotalAmount = 1_000_000m, FinalAmount = 1_000_000m, PaidAmount = 300_000m,
                PaymentStatus = InvoiceConstants.PartiallyRefunded, CreatedAt = At
            });
            _dbContext.Payments.AddRange(
                NewPayment(11, 300_000m, PaymentConstants.Confirmed),
                // Undone at the desk (Hoàn tác): no money came in
                NewPayment(12, 200_000m, PaymentConstants.Voided));
            _dbContext.RefundAdjustmentRequests.AddRange(
                // Paid 150.000, work done 50.000: approving set Amount to 100.000, the money given back
                NewRefund(1, 100_000m, 50_000m, PaymentConstants.RefundRequestStatus.Processed, At.AddHours(1)),
                // Approved but not paid out yet, and one paid out the day before: not money given back that day
                NewRefund(2, 70_000m, 0m, PaymentConstants.RefundRequestStatus.Approved, null),
                NewRefund(3, 40_000m, 0m, PaymentConstants.RefundRequestStatus.Processed, At.AddDays(-1)));
            await _dbContext.SaveChangesAsync();
            _dbContext.ChangeTracker.Clear();
        }

#if !REPORT_TESTS
        [Fact]
        public async Task Daily_RefundTotal_IsTheMoneyPaidBack_NotLessTheWorkDoneAgain()
        {
            await SeedAsync();

            var result = await _service.GetDailyAsync(Day);

            result.RefundTotal.Should().Be(100_000m);
            result.Refunds.Should().ContainSingle().Which.Amount.Should().Be(100_000m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Daily_UndoneReceipts_AreNotCountedAsCollected()
        {
            await SeedAsync();

            var result = await _service.GetDailyAsync(Day);

            result.CashCollected.Should().Be(300_000m);
            result.TransferConfirmed.Should().Be(0m);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void Controller_ReceptionistMayRead_OnlyTheManagerConfirms()
        {
            var classRoles = typeof(ReconciliationsController).GetCustomAttribute<AuthorizeAttribute>()!.Roles!.Split(',');
            classRoles.Should().BeEquivalentTo(RoleConstants.ClinicManagerRole, RoleConstants.ReceptionistRole);

            var confirm = typeof(ReconciliationsController).GetMethod(nameof(ReconciliationsController.ConfirmAsync))!;
            confirm.GetCustomAttribute<AuthorizeAttribute>()!.Roles.Should().Be(RoleConstants.ClinicManagerRole);
        }
#endif
    }
}
