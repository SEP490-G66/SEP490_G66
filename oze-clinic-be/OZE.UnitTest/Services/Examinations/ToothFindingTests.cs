using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // Shared setup for the findings per tooth ("Khám & Chẩn đoán"): an open examination with one finding on tooth 36
    public abstract class ToothFindingTestBase : ExaminationWorkTestBase
    {
        protected const long FindingId = 31;

        protected ExaminationToothFinding WithCaries()
        {
            var finding = new ExaminationToothFinding
            {
                Id = FindingId,
                ExaminationId = ExaminationId,
                PatientId = _exam.PatientId,
                ToothNumber = "36",
                Condition = "Sau rang",
                Surfaces = "O",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5)
            };
            _exam.ToothFindings.Add(finding);
            return finding;
        }

        protected static SaveToothFindingRequest ValidRequest() => new()
        {
            ToothNumber = "36",
            Condition = "Sau rang",
            Surfaces = new List<string> { "O" },
            Notes = "Sau nga"
        };
    }

    // OZ-EXAM-06 GetToothFindings
    [Trait("Tab", "OZ-EXAM-06")]
    public class GetToothFindingsTests : ToothFindingTestBase
    {
        // UTCID01 (N): the findings come back ordered by tooth number, then by the time they were written
        [Fact]
        public async Task GetToothFindingsAsync_ShouldReturnFindingsOrderedByTooth()
        {
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 1, ToothNumber = "46", Condition = "Mat rang", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-9) });
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 2, ToothNumber = "16", Condition = "Tram", Surfaces = "M,O", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-8) });
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 3, ToothNumber = "16", Condition = "Sau rang", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-7) });

            var result = await _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            result.Select(x => x.Id).Should().Equal(2, 3, 1);
            result[0].Surfaces.Should().Equal("M", "O");
            result[1].Surfaces.Should().BeEmpty();
        }

        // UTCID02 (B): nothing recorded yet
        [Fact]
        public async Task GetToothFindingsAsync_ShouldReturnEmpty_WhenNothingRecorded()
        {
            var result = await _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            result.Should().BeEmpty();
        }

        // UTCID03 (A): the examination does not exist
        [Fact]
        public async Task GetToothFindingsAsync_ShouldThrow_WhenExaminationNotFound()
        {
            var act = () => _service.GetToothFindingsAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
        }

        // UTCID04 (A): another doctor's examination
        [Fact]
        public async Task GetToothFindingsAsync_ShouldThrow_WhenNotExaminingDoctor()
        {
            _exam.DoctorId = 99;

            var act = () => _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NotExaminingDoctor);
        }
    }

    // OZ-EXAM-07 AddToothFinding
    [Trait("Tab", "OZ-EXAM-07")]
    public class AddToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): the finding is saved trimmed, with the surfaces upper-cased, de-duplicated and in M, O, D, B, L order
        [Fact]
        public async Task AddToothFindingAsync_ShouldSaveNormalizedFinding()
        {
            var request = new SaveToothFindingRequest
            {
                ToothNumber = " 36 ",
                Condition = " Sau rang ",
                Surfaces = new List<string> { "o", " m ", "O", "" },
                Notes = " Sau nga ",
                IsReplaced = true
            };

            var result = await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            var saved = _exam.ToothFindings.Should().ContainSingle().Subject;
            saved.ExaminationId.Should().Be(ExaminationId);
            saved.PatientId.Should().Be(_exam.PatientId);
            saved.ToothNumber.Should().Be("36");
            saved.Condition.Should().Be("Sau rang");
            saved.Surfaces.Should().Be("M,O");
            saved.Notes.Should().Be("Sau nga");
            saved.IsReplaced.Should().BeTrue();
            saved.UpdatedAt.Should().BeNull();
            result.Should().ContainSingle();
            result[0].Surfaces.Should().Equal("M", "O");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): no surface and a blank note are stored as nothing
        [Fact]
        public async Task AddToothFindingAsync_ShouldStoreNull_WhenSurfacesAndNotesEmpty()
        {
            var request = new SaveToothFindingRequest { ToothNumber = "21", Condition = "Khoe", Surfaces = null, Notes = "   " };

            var result = await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            var saved = _exam.ToothFindings.Should().ContainSingle().Subject;
            saved.Surfaces.Should().BeNull();
            saved.Notes.Should().BeNull();
            result[0].Surfaces.Should().BeEmpty();
        }

        // UTCID03 (N): a tooth may have several findings
        [Fact]
        public async Task AddToothFindingAsync_ShouldAllowSeveralFindingsOnOneTooth()
        {
            WithCaries();

            var result = await _service.AddToothFindingAsync(DoctorUserId, ExaminationId,
                new SaveToothFindingRequest { ToothNumber = "36", Condition = "Viem tuy" });

            result.Should().HaveCount(2);
            result.Should().OnlyContain(x => x.ToothNumber == "36");
        }

        // UTCID04 (B): the first and last tooth of the permanent and baby quadrants are valid FDI numbers
        [Theory]
        [InlineData("11")]
        [InlineData("18")]
        [InlineData("41")]
        [InlineData("48")]
        [InlineData("51")]
        [InlineData("55")]
        [InlineData("81")]
        [InlineData("85")]
        public async Task AddToothFindingAsync_ShouldAccept_WhenToothNumberIsAtTheEdgeOfTheRange(string tooth)
        {
            var result = await _service.AddToothFindingAsync(DoctorUserId, ExaminationId,
                new SaveToothFindingRequest { ToothNumber = tooth, Condition = "Sau rang" });

            result.Should().ContainSingle(x => x.ToothNumber == tooth);
        }

        // UTCID05 (B): a tooth number outside the FDI chart is refused
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("9")]
        [InlineData("123")]
        [InlineData("ab")]
        [InlineData("00")]
        [InlineData("10")]
        [InlineData("19")]
        [InlineData("49")]
        [InlineData("50")]
        [InlineData("56")]
        [InlineData("86")]
        [InlineData("99")]
        public async Task AddToothFindingAsync_ShouldThrow_WhenToothNumberInvalid(string? tooth)
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId,
                new SaveToothFindingRequest { ToothNumber = tooth, Condition = "Sau rang" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            _exam.ToothFindings.Should().BeEmpty();
        }

        // UTCID06 (A): the condition is blank
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task AddToothFindingAsync_ShouldThrow_WhenConditionBlank(string? condition)
        {
            var request = ValidRequest();
            request.Condition = condition;

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
        }

        // UTCID07 (B): the condition is exactly at the limit, then one character over it
        [Fact]
        public async Task AddToothFindingAsync_ShouldAcceptConditionAtLimit_AndRefuseOneOver()
        {
            var request = ValidRequest();
            request.Condition = new string('a', ExaminationConstants.ToothFindingConditionMaxLength);
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);
            _exam.ToothFindings.Should().ContainSingle();

            request.Condition = new string('a', ExaminationConstants.ToothFindingConditionMaxLength + 1);
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // UTCID08 (B): the notes are exactly at the limit, then one character over it
        [Fact]
        public async Task AddToothFindingAsync_ShouldAcceptNotesAtLimit_AndRefuseOneOver()
        {
            var request = ValidRequest();
            request.Notes = new string('a', DentalChartConstants.NotesMaxLength);
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);
            _exam.ToothFindings.Should().ContainSingle();

            request.Notes = new string('a', DentalChartConstants.NotesMaxLength + 1);
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNotesTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // UTCID09 (A): a surface outside M, O, D, B, L
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenSurfaceInvalid()
        {
            var request = ValidRequest();
            request.Surfaces = new List<string> { "O", "X" };

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingSurfaceInvalid);
            _exam.ToothFindings.Should().BeEmpty();
        }

        // UTCID10 (A): a locked examination is changed only by an addendum
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, ValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID11 (A): another doctor's examination
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenNotExaminingDoctor()
        {
            _exam.DoctorId = 99;

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, ValidRequest());

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NotExaminingDoctor);
        }
    }

    // OZ-EXAM-08 UpdateToothFinding
    [Trait("Tab", "OZ-EXAM-08")]
    public class UpdateToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): every field of the finding is replaced and the update time is set
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldReplaceTheFields()
        {
            var finding = WithCaries();
            var request = new SaveToothFindingRequest
            {
                ToothNumber = "37",
                Condition = " Viem tuy ",
                Surfaces = new List<string> { "d", "b" },
                Notes = " Dau nhieu ",
                IsReplaced = true
            };

            var result = await _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, FindingId, request);

            finding.ToothNumber.Should().Be("37");
            finding.Condition.Should().Be("Viem tuy");
            finding.Surfaces.Should().Be("D,B");
            finding.Notes.Should().Be("Dau nhieu");
            finding.IsReplaced.Should().BeTrue();
            finding.UpdatedAt.Should().NotBeNull();
            result.Should().ContainSingle(x => x.Id == FindingId && x.ToothNumber == "37");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): sending no surface and no note clears them
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldClearSurfacesAndNotes_WhenEmpty()
        {
            var finding = WithCaries();
            finding.Notes = "Cu";

            await _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, FindingId,
                new SaveToothFindingRequest { ToothNumber = "36", Condition = "Sau rang", Surfaces = new List<string>(), Notes = null });

            finding.Surfaces.Should().BeNull();
            finding.Notes.Should().BeNull();
        }

        // UTCID03 (A): the finding is not in this examination
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            WithCaries();

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 99, ValidRequest());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
        }

        // UTCID04 (A): invalid input leaves the finding as it was
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenToothNumberInvalid()
        {
            var finding = WithCaries();
            var request = ValidRequest();
            request.ToothNumber = "99";

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, FindingId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            finding.ToothNumber.Should().Be("36");
            finding.UpdatedAt.Should().BeNull();
        }

        // UTCID05 (A): the condition is blank
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenConditionBlank()
        {
            WithCaries();
            var request = ValidRequest();
            request.Condition = "  ";

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, FindingId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
        }

        // UTCID06 (A): a locked examination
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenLocked()
        {
            WithCaries();
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, FindingId, ValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // OZ-EXAM-26 DeleteToothFinding
    [Trait("Tab", "OZ-EXAM-26")]
    public class DeleteToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): the finding is removed, the others stay in the answer
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldRemoveTheFinding()
        {
            WithCaries();
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 32, ToothNumber = "46", Condition = "Mat rang", CreatedAt = DateTimeOffset.UtcNow });

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, FindingId);

            result.Should().ContainSingle(x => x.Id == 32);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.Is<ExaminationToothFinding>(x => x.Id == FindingId)), Times.Once);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): removing the only finding leaves none
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldReturnEmpty_WhenLastRemoved()
        {
            WithCaries();

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, FindingId);

            result.Should().BeEmpty();
        }

        // UTCID03 (A): the finding is not in this examination
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            WithCaries();

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.IsAny<ExaminationToothFinding>()), Times.Never);
        }

        // UTCID04 (A): a locked examination
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenLocked()
        {
            WithCaries();
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, FindingId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.IsAny<ExaminationToothFinding>()), Times.Never);
        }
    }
}
