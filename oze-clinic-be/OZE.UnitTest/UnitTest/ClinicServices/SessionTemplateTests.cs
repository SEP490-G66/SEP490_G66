using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.ClinicServices
{
    public class SessionTemplateTests : ClinicServiceTestBase
    {
        private Service Braces() => new() { Id = 7, ServiceCode = "DV007", ServiceName = "Niềng răng thẩm mỹ", ReferencePrice = 12_000_000 };

        private static SaveServiceSessionTemplateRequest Request(params (string Content, int Percent)[] sessions) => new()
        {
            Sessions = sessions.Select(s => new ServiceSessionTemplateItemDto { Content = s.Content, Percent = s.Percent }).ToList()
        };

        private Service Setup()
        {
            var service = Braces();
            _serviceRepositoryMock.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(service);
            return service;
        }

#if !REPORT_TESTS
        [Fact]
        public async Task Saves_the_sessions_trimmed_and_returns_them()
        {
            var service = Setup();

            var result = await _service.SaveSessionTemplateAsync(7, Request(("  Gắn mắc cài  ", 30), ("Siết răng", 30), ("Tháo mắc cài", 40)));

            result.Success.Should().BeTrue();
            result.Data!.SessionTemplate.Select(s => (s.Content, s.Percent)).Should().Equal(("Gắn mắc cài", 30), ("Siết răng", 30), ("Tháo mắc cài", 40));
            service.SessionTemplate.Should().NotBeNull();
            _serviceRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task An_empty_list_removes_the_template()
        {
            var service = Setup();
            service.SessionTemplate = "[{\"content\":\"Gắn mắc cài\",\"percent\":100}]";

            var result = await _service.SaveSessionTemplateAsync(7, Request());

            result.Success.Should().BeTrue();
            service.SessionTemplate.Should().BeNull();
            result.Data!.SessionTemplate.Should().BeEmpty();
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData(30, 30, 30)]
        [InlineData(60, 30, 20)]
        [InlineData(-10, 60, 50)]
        public async Task Refuses_percentages_that_do_not_add_up_to_100(int first, int second, int third)
        {
            Setup();

            var result = await _service.SaveSessionTemplateAsync(7, Request(("Buổi 1", first), ("Buổi 2", second), ("Buổi 3", third)));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.SessionTemplatePercentInvalid);
            _serviceRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task A_session_may_collect_nothing()
        {
            Setup();

            var result = await _service.SaveSessionTemplateAsync(7, Request(("Gắn mắc cài", 50), ("Tái khám", 0), ("Tháo mắc cài", 50)));

            result.Success.Should().BeTrue();
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("   ")]
        [InlineData(null)]
        public async Task Refuses_a_session_without_content(string? content)
        {
            Setup();

            var result = await _service.SaveSessionTemplateAsync(7, Request((content!, 100)));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.SessionTemplateContentInvalid);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Refuses_a_content_over_200_characters()
        {
            Setup();

            var result = await _service.SaveSessionTemplateAsync(7, Request((new string('a', 201), 100)));

            result.Message.Should().Be(ErrorConstants.ServiceMessage.SessionTemplateContentInvalid);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Refuses_more_than_20_sessions()
        {
            Setup();
            var sessions = Enumerable.Range(1, 21).Select(i => ($"Buổi {i}", i == 1 ? 80 : 1)).ToArray();

            var result = await _service.SaveSessionTemplateAsync(7, Request(sessions));

            result.Message.Should().Be(ErrorConstants.ServiceMessage.SessionTemplateTooManySessions);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Says_when_the_service_does_not_exist()
        {
            _serviceRepositoryMock.Setup(r => r.GetByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((Service?)null);

            var result = await _service.SaveSessionTemplateAsync(99, Request(("Buổi 1", 100)));

            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
        }
#endif
    }
}
