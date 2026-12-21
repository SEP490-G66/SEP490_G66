using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Quản lý phiếu thu: the search box finds a patient by name, code or phone, or a receipt by its code
    [Trait("Tab", "Cashier-ReceiptList")]
    public class CashierReceiptListTests
    {
        private static readonly DateOnly Day = new(2026, 12, 1);
        // 10:00 and 11:00 clinic time (UTC+7) on that day
        private static readonly DateTimeOffset Morning = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly CashierService _service;

        private readonly CashierPatientInfo _ha = new() { Id = 5, Code = "BN000211", Name = "Dinh Thu Ha", Phone = "0912000111" };
        private readonly CashierPatientInfo _mai = new() { Id = 6, Code = "BN000212", Name = "Tran Thi Mai", Phone = "0987000222" };

        public CashierReceiptListTests()
        {
            _service = new CashierService(_repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);

            _repo.Setup(r => r.GetPatientIdsWithPaymentsAsync(It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<int> { _ha.Id, _mai.Id });
            _repo.Setup(r => r.GetPatientAsync(_ha.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_ha);
            _repo.Setup(r => r.GetPatientAsync(_mai.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_mai);
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<CashierPatientInfo> patients, CancellationToken _) => patients.Select(AccountOf).ToList());
            _repo.Setup(r => r.GetOpenSessionStartsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, DateTimeOffset>());
        }

        private CashierAccountResponse AccountOf(CashierPatientInfo patient) => new()
        {
            Patient = patient,
            Receipts = patient.Id == _ha.Id
                ? new List<CashierReceiptData> { Receipt("PT-261201-000124", patient.Id, 0), Receipt("PT-261201-000125", patient.Id, 1) }
                : new List<CashierReceiptData> { Receipt("PT-261201-000130", patient.Id, 2) }
        };

        private static CashierReceiptData Receipt(string id, int patientId, int hours) => new()
        {
            Id = id,
            PatientId = patientId,
            Status = CashierConstants.ReceiptStatus.Confirmed,
            CreatedAt = Morning.AddHours(hours)
        };

        private async Task<List<CashierReceiptListItem>> Search(string? search) =>
            (await _service.GetReceiptsAsync(new CashierReceiptQuery { Date = Day, Search = search })).Items;

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldReturnEveryReceiptOfTheDay_WhenNothingIsTyped()
        {
            var result = await Search(null);

            result.Select(r => r.Id).Should().Equal("PT-261201-000130", "PT-261201-000125", "PT-261201-000124");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldFindTheReceipt_WhenItsCodeIsTyped()
        {
            var result = await Search("pt-261201-000125");

            result.Should().ContainSingle().Which.Id.Should().Be("PT-261201-000125");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldFindThePatientsReceipts_WhenThePhoneIsTyped()
        {
            var result = await Search("0987 000 222");

            result.Should().ContainSingle().Which.PatientName.Should().Be(_mai.Name);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldFindThePatientsReceipts_WhenTheNameIsTyped()
        {
            var result = await Search("Thu Ha");

            result.Select(r => r.Id).Should().BeEquivalentTo("PT-261201-000124", "PT-261201-000125");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldFindNothing_WhenNoPatientNorReceiptMatches()
        {
            var result = await Search("PT-261130");

            result.Should().BeEmpty();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldSumTheWholeDay_WhateverIsTypedOrFiltered()
        {
            var result = await _service.GetReceiptsAsync(new CashierReceiptQuery { Date = Day, Search = "Mai", Status = CashierConstants.ReceiptStatus.Pending });

            result.Items.Should().BeEmpty();
            result.Day!.ConfirmedCount.Should().Be(3);
            result.Day.ConfirmedTotal.Should().Be(0);
            result.TotalCount.Should().Be(0);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldPutAWaitingTransferFirst_AndGiveOnePageWithTheTotal()
        {
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<CashierPatientInfo> patients, CancellationToken _) => patients.Select(p =>
                {
                    var account = AccountOf(p);
                    account.Receipts.Where(r => r.Id == "PT-261201-000124").ToList().ForEach(r => r.Status = CashierConstants.ReceiptStatus.Pending);
                    return account;
                }).ToList());

            var first = await _service.GetReceiptsAsync(new CashierReceiptQuery { Date = Day, Page = 1, PageSize = 2 });
            var second = await _service.GetReceiptsAsync(new CashierReceiptQuery { Date = Day, Page = 2, PageSize = 2 });

            first.Items.Select(r => r.Id).Should().Equal("PT-261201-000124", "PT-261201-000130");
            second.Items.Select(r => r.Id).Should().Equal("PT-261201-000125");
            first.TotalCount.Should().Be(3);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_ShouldRefuse_AnUnknownStatus()
        {
            var act = () => _service.GetReceiptsAsync(new CashierReceiptQuery { Date = Day, Status = "REJECTED" });

            await act.Should().ThrowAsync<Exception>();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_AllDays_ShouldAskForThePage_AndKeepTheDatabaseOrder()
        {
            _repo.Setup(r => r.GetRecentReceiptKeysAsync(null, null, null, false, 2, 2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierReceiptKeyPage
                {
                    Keys = new List<CashierReceiptKey>
                    {
                        new() { PatientId = _ha.Id, ReceiptId = "PT-261201-000124" },
                        new() { PatientId = _mai.Id, ReceiptId = "PT-261201-000130" }
                    },
                    Total = 5
                });

            var result = await _service.GetReceiptsAsync(new CashierReceiptQuery { AllDays = true, Page = 2, PageSize = 2 });

            result.Items.Select(r => r.Id).Should().Equal("PT-261201-000124", "PT-261201-000130");
            result.TotalCount.Should().Be(5);
            result.Day.Should().BeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetReceiptsAsync_AllDays_ShouldAskTheDatabase_ForTheMatchingPatientsOrReceiptCode()
        {
            _repo.Setup(r => r.GetCandidatePatientsAsync(It.IsAny<CancellationToken>(), It.IsAny<DateOnly?>())).ReturnsAsync(new List<CashierPatientInfo> { _ha, _mai });
            _repo.Setup(r => r.GetRecentReceiptKeysAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierReceiptKeyPage { Keys = new() { new() { PatientId = _mai.Id, ReceiptId = "PT-261201-000130" } }, Total = 1 });

            var result = await _service.GetReceiptsAsync(new CashierReceiptQuery { AllDays = true, Search = "Mai", Status = CashierConstants.ReceiptStatus.Reported });

            result.Items.Should().BeEmpty("the receipt was never reported");
            _repo.Verify(r => r.GetRecentReceiptKeysAsync(
                It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { _mai.Id })), "Mai",
                It.Is<IReadOnlyCollection<string>>(s => s.SequenceEqual(new[] { PaymentConstants.Confirmed })),
                true, 0, CashierConstants.ReceiptPage.Default, It.IsAny<CancellationToken>()), Times.Once);
        }
#endif
    }
}
