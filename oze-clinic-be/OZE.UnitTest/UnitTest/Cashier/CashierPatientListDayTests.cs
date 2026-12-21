using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // Danh sách thanh toán: only the patients who came on the day picked, a typed search within that day
    [Trait("Tab", "Cashier-Payments")]
    public class CashierPatientListDayTests
    {
        private static readonly DateOnly Day = new(2026, 12, 1);

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly CashierService _service;

        private readonly CashierPatientInfo _today = new() { Id = 1, Code = "BN000001", Name = "Nguyen Van An", Phone = "0912000001" };
        private readonly CashierPatientInfo _yesterday = new() { Id = 2, Code = "BN000002", Name = "Nguyen Van Binh", Phone = "0912000002" };

        public CashierPatientListDayTests()
        {
            _service = new CashierService(_repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);
            _repo.Setup(r => r.GetCandidatePatientsAsync(It.IsAny<CancellationToken>(), It.IsAny<DateOnly?>()))
                .ReturnsAsync(new List<CashierPatientInfo> { _today, _yesterday });
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<CashierPatientInfo> patients, CancellationToken _) => patients.Select(AccountOf).ToList());
        }

        // A walk-in visit worth 300.000 đ, not paid: on the day for the first patient, the day before for the second
        private CashierAccountResponse AccountOf(CashierPatientInfo patient) => new()
        {
            Patient = patient,
            Visits =
            {
                new CashierVisitData
                {
                    Id = patient.Id,
                    PatientId = patient.Id,
                    StartAt = (patient.Id == _today.Id ? Day : Day.AddDays(-1)).ToString("yyyy-MM-dd") + "T09:00",
                    Amount = 300_000m,
                    Finished = true
                }
            }
        };

        private async Task<List<string>> Names(string? search) =>
            (await _service.GetPatientsAsync(new CashierPatientQuery { Date = Day, SearchKeyword = search, PageNumber = 1, PageSize = 20 }))
                .Items.Select(p => p.Name).ToList();

#if !REPORT_TESTS
        [Fact]
        public async Task GetPatientsAsync_ShouldListOnlyThePatientsOfTheDay()
        {
            (await Names(null)).Should().Equal("Nguyen Van An");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetPatientsAsync_ShouldSearchWithinTheDay_NotEveryDay()
        {
            (await Names("nguyen van")).Should().Equal("Nguyen Van An");
            (await Names("binh")).Should().BeEmpty();
        }
#endif
    }
}
