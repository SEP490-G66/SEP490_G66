using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // An invoice line of a booked service is named after what was done (the variant: "Lấy cao răng"), not the service
    // group ("Nha khoa tổng quát"); the receipt list shows those names, the first two and "+N"
    [Trait("Tab", "Cashier-ItemNames")]
    public class InvoiceItemNameTests
    {
        private const int PatientId = 7;
        private const long VisitId = 50;
        private const string UserId = "desk-1";

        private static readonly Service Exam = new() { Id = 1, ServiceCode = "DV001", ServiceName = "Khám tổng quát & tư vấn" };
        private static readonly Service General = new() { Id = 13, ServiceName = "Nha khoa tổng quát" };

        private static AppointmentServiceItem Booked(long id, Service service, decimal price, string? variant = null) => new()
        {
            Id = id,
            AppointmentId = VisitId,
            ServiceId = service.Id,
            Service = service,
            VariantId = variant == null ? null : 36,
            Variant = variant == null ? null : new ServiceVariant { Id = 36, ServiceId = service.Id, VariantName = variant },
            PriceAtBooking = price
        };

#if !REPORT_TESTS
        [Fact]
        public void Of_ShouldUseTheVariantName_WhenTheServiceWasBookedWithAVariant()
        {
            var item = Booked(2, General, 300_000m, "Lấy cao răng");

            InvoiceLineName.Of(item).Should().Be("Lấy cao răng");
            InvoiceLineName.DescriptionOf(item).Should().Be("Nha khoa tổng quát");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void Of_ShouldUseTheServiceName_WhenTheServiceWasBookedAsAWhole()
        {
            var item = Booked(1, Exam, 150_000m);

            InvoiceLineName.Of(item).Should().Be("Khám tổng quát & tư vấn");
            InvoiceLineName.DescriptionOf(item).Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData(new[] { "Khám tổng quát & tư vấn", "Lấy cao răng" }, "Khám tổng quát & tư vấn, Lấy cao răng")]
        [InlineData(new[] { "Khám tổng quát & tư vấn", "Lấy cao răng", "Trám răng", "Panorama" }, "Khám tổng quát & tư vấn, Lấy cao răng +2")]
        [InlineData(new[] { "Panorama" }, "Panorama")]
        public void ItemNames_ShouldListTheFirstTwoAndCountTheRest(string[] names, string expected)
        {
            CashierService.ItemNames(names).Should().Be(expected);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void ItemNames_ShouldBeNull_WhenThereIsNoItem()
        {
            CashierService.ItemNames(new[] { " ", "" }).Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        // "Khoản thu" of the receipt list: the items the visit line paid for, not "Lượt khám lẻ · <services>"
        [Fact]
        public async Task GetReceiptsAsync_ShouldListTheItemNamesOfAVisitLine()
        {
            var repo = new Mock<ICashierRepository>();
            var patient = new CashierPatientInfo { Id = PatientId, Code = "BN900154", Name = "TEST Nguyễn Minh Anh" };
            repo.Setup(r => r.GetPatientIdsWithPaymentsAsync(It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<int> { PatientId });
            repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>())).ReturnsAsync(patient);
            repo.Setup(r => r.GetOpenSessionStartsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, DateTimeOffset>());
            var items = new[] { "Khám tổng quát & tư vấn", "Lấy cao răng", "Panorama" }
                .Select(n => new CashierReceiptItemData { Name = n, Amount = 100_000m })
                .ToList();
            repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CashierAccountResponse>
                {
                    new()
                    {
                        Patient = patient,
                        Receipts = new List<CashierReceiptData>
                        {
                            new()
                            {
                                Id = "PT-261213-198009",
                                PatientId = PatientId,
                                Status = CashierConstants.ReceiptStatus.Confirmed,
                                CreatedAt = new DateTimeOffset(2026, 12, 13, 2, 18, 0, TimeSpan.Zero),
                                Lines = new List<CashierReceiptLineData>
                                {
                                    new() { Kind = CashierConstants.LineKind.VisitService, VisitId = VisitId, Amount = 300_000m, Items = items }
                                }
                            }
                        }
                    }
                });
            var service = new CashierService(repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);

            var result = await service.GetReceiptsAsync(new CashierReceiptQuery { Date = new DateOnly(2026, 12, 13) });

            result.Items.Should().ContainSingle().Which.Items.Should().Equal("Khám tổng quát & tư vấn, Lấy cao răng +1");
        }
#endif

#if !REPORT_TESTS
        // Taking the money of a finished walk-in visit with no invoice yet: the invoice has the exam fee only; the service
        // picked when booking (Lấy cao răng) is charged through the treatment plan when it is done, never as booked
        [Fact]
        public async Task CreateReceiptAsync_ShouldInvoiceOnlyTheExamFee_OfTheBookedServices()
        {
            var repo = new Mock<ICashierRepository>();
            var sessions = new Mock<ICashSessionRepository>();
            sessions.Setup(r => r.GetOpenByUserAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(new CashSession());
            var patient = new CashierPatientInfo { Id = PatientId, Code = "BN900154", Name = "TEST Nguyễn Minh Anh" };
            repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>())).ReturnsAsync(patient);
            repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            repo.Setup(r => r.GetTrackedVisitInvoiceAsync(VisitId, It.IsAny<CancellationToken>())).ReturnsAsync((Invoice?)null);
            repo.Setup(r => r.GetSessionServicesByAppointmentAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<long, HashSet<int>>());
            repo.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.GeneralExamServiceCode, It.IsAny<CancellationToken>())).ReturnsAsync("DV001");
            repo.Setup(r => r.GetVisitAsync(PatientId, VisitId, It.IsAny<CancellationToken>())).ReturnsAsync(new Appointment
            {
                Id = VisitId,
                PatientId = PatientId,
                Status = AppointmentConstants.CompletedStatus,
                ServiceItems = new List<AppointmentServiceItem> { Booked(1, Exam, 150_000m), Booked(2, General, 300_000m, "Lấy cao răng") }
            });
            Invoice? saved = null;
            repo.Setup(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>())).Callback((Invoice i, CancellationToken _) => saved = i);
            // The account before the money (a finished visit of 150.000 ₫, the exam) and after it (the receipt just saved)
            repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<CashierAccountResponse>
                {
                    new()
                    {
                        Patient = patient,
                        Visits = new List<CashierVisitData>
                        {
                            new() { Id = VisitId, PatientId = PatientId, AppointmentId = VisitId, StartAt = "2026-12-13T09:00", Amount = 150_000m, Finished = true }
                        },
                        Receipts = saved == null
                            ? new List<CashierReceiptData>()
                            : new List<CashierReceiptData> { new() { Id = saved.Payments.First().ReceiptCode!, PatientId = PatientId } }
                    }
                });
            var service = new CashierService(repo.Object, sessions.Object, new Mock<IAuditLogService>().Object);

            await service.CreateReceiptAsync(new CreateReceiptRequest
            {
                PatientId = PatientId,
                PaymentMethod = PaymentConstants.Cash,
                Lines = new List<CreateReceiptLineRequest> { new() { Kind = CashierConstants.LineKind.VisitService, VisitId = VisitId, Amount = 150_000m } }
            }, UserId);

            saved.Should().NotBeNull();
            saved!.Items.Select(i => i.ServiceName).Should().Equal("Khám tổng quát & tư vấn");
            saved.FinalAmount.Should().Be(150_000m);
            // Two desks taking this money at once: the patient's account is locked before anything is read, so the
            // later receipt sees this invoice (no second one) and what was paid on it
            repo.Verify(r => r.LockPatientAccountAsync(PatientId, It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // The lock comes before the account is read: reading first would let two receipts both see "no invoice yet"
        [Fact]
        public async Task CreateReceiptAsync_ShouldLockThePatientAccount_BeforeReadingIt()
        {
            var order = new List<string>();
            var repo = new Mock<ICashierRepository>();
            var sessions = new Mock<ICashSessionRepository>();
            sessions.Setup(r => r.GetOpenByUserAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(new CashSession());
            var patient = new CashierPatientInfo { Id = PatientId, Code = "BN900154", Name = "TEST Nguyễn Minh Anh" };
            repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>())).ReturnsAsync(patient);
            repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            repo.Setup(r => r.LockPatientAccountAsync(PatientId, It.IsAny<CancellationToken>())).Callback(() => order.Add("lock")).Returns(Task.CompletedTask);
            // Nothing left to pay: the receipt is refused after the account was read
            repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .Callback(() => order.Add("read"))
                .ReturnsAsync(new List<CashierAccountResponse> { new() { Patient = patient } });
            var service = new CashierService(repo.Object, sessions.Object, new Mock<IAuditLogService>().Object);

            var act = () => service.CreateReceiptAsync(new CreateReceiptRequest
            {
                PatientId = PatientId,
                PaymentMethod = PaymentConstants.Cash,
                Lines = new List<CreateReceiptLineRequest> { new() { Kind = CashierConstants.LineKind.VisitService, VisitId = VisitId, Amount = 150_000m } }
            }, UserId);

            await act.Should().ThrowAsync<Exception>();
            order.Should().StartWith(new[] { "lock", "read" });
        }
#endif
    }
}
