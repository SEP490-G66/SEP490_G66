using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // Shared setup for the findings recorded per tooth
    public abstract class ToothFindingTestBase : ExaminationWorkTestBase
    {
        protected ExaminationToothFinding AddFinding(long id, string tooth, string condition, string? surfaces = null, string? notes = null)
        {
            var finding = new ExaminationToothFinding
            {
                Id = id,
                ExaminationId = ExaminationId,
                PatientId = _exam.PatientId,
                ToothNumber = tooth,
                Condition = condition,
                Surfaces = surfaces,
                Notes = notes,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-id)
            };
            _exam.ToothFindings.Add(finding);
            return finding;
        }

        protected static SaveToothFindingRequest Finding(string? tooth = "36", string? condition = "Sau rang", List<string>? surfaces = null, string? notes = null, bool isReplaced = false) =>
            new() { ToothNumber = tooth, Condition = condition, Surfaces = surfaces, Notes = notes, IsReplaced = isReplaced };
    }

    // OZ-EXAM-26 GetToothFindings
    [Trait("Tab", "OZ-EXAM-26")]
    public class GetToothFindingsTests : ToothFindingTestBase
    {
        // UTCID01 (N): the findings come back ordered by tooth number
        [Fact]
        public async Task GetToothFindingsAsync_ShouldReturnFindingsOrderedByTooth()
        {
            AddFinding(1, "46", "Mat rang");
            AddFinding(2, "16", "Tram", "M,O");
            AddFinding(3, "16", "Sau rang");

            var result = await _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            result.Should().HaveCount(3);
            result.Select(x => x.ToothNumber).Should().Equal("16", "16", "46");
            result.Single(x => x.Condition == "Tram").Surfaces.Should().Equal("M", "O");
        }

        // UTCID02 (B): no finding recorded yet
        [Fact]
        public async Task GetToothFindingsAsync_ShouldReturnEmpty_WhenNoFinding()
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

    // OZ-EXAM-27 AddToothFinding
    [Trait("Tab", "OZ-EXAM-27")]
    public class AddToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): values are trimmed, surfaces upper-cased, de-duplicated and kept in M, O, D, B, L order
        [Fact]
        public async Task AddToothFindingAsync_ShouldSaveCleanedFinding()
        {
            var request = Finding(" 36 ", " Sau rang ", new List<string> { "o", " m ", "O", "" }, " Sau nga ", isReplaced: true);

            var result = await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, request);

            var saved = _exam.ToothFindings.Should().ContainSingle().Subject;
            saved.ToothNumber.Should().Be("36");
            saved.Condition.Should().Be("Sau rang");
            saved.Surfaces.Should().Be("M,O");
            saved.Notes.Should().Be("Sau nga");
            saved.IsReplaced.Should().BeTrue();
            saved.PatientId.Should().Be(_exam.PatientId);
            result.Should().ContainSingle().Which.Surfaces.Should().Equal("M", "O");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): a number outside the FDI chart
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenToothNumberInvalid()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("99"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            _exam.ToothFindings.Should().BeEmpty();
        }

        // UTCID03 (A): the condition is blank
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenConditionMissing()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", "   "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
        }

        // UTCID04 (B): condition of 100 characters is accepted, 101 is refused
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenConditionTooLong()
        {
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", new string('a', ExaminationConstants.ToothFindingConditionMaxLength)));

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", new string('a', ExaminationConstants.ToothFindingConditionMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // UTCID05 (B): notes of 500 characters are accepted, 501 are refused
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenNotesTooLong()
        {
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(notes: new string('a', DentalChartConstants.NotesMaxLength)));

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(notes: new string('a', DentalChartConstants.NotesMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNotesTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // UTCID06 (A): a surface outside M, O, D, B, L
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenSurfaceInvalid()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(surfaces: new List<string> { "O", "X" }));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingSurfaceInvalid);
        }

        // UTCID07 (A): the examination is locked
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenExaminationLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // OZ-EXAM-28 UpdateToothFinding
    [Trait("Tab", "OZ-EXAM-28")]
    public class UpdateToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): every field of the finding is replaced with the cleaned values
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldReplaceFields()
        {
            var finding = AddFinding(31, "36", "Sau rang", "O");

            var result = await _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31,
                Finding("37", " Viem tuy ", new List<string> { "d", "b" }, " Dau nhieu ", isReplaced: true));

            finding.ToothNumber.Should().Be("37");
            finding.Condition.Should().Be("Viem tuy");
            finding.Surfaces.Should().Be("D,B");
            finding.Notes.Should().Be("Dau nhieu");
            finding.IsReplaced.Should().BeTrue();
            finding.UpdatedAt.Should().NotBeNull();
            result.Should().ContainSingle().Which.Surfaces.Should().Equal("D", "B");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): empty surfaces and no notes clear the old values
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldClearSurfacesAndNotes()
        {
            var finding = AddFinding(31, "36", "Sau rang", "O", "Cu");

            await _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("36", "Sau rang", new List<string>(), null));

            finding.Surfaces.Should().BeNull();
            finding.Notes.Should().BeNull();
        }

        // UTCID03 (A): the finding is not on this examination
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 99, Finding());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
        }

        // UTCID04 (A): the new tooth number is not on the FDI chart
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenToothNumberInvalid()
        {
            var finding = AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("99"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            finding.ToothNumber.Should().Be("36");
        }

        // UTCID05 (A): the condition is blank
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenConditionMissing()
        {
            var finding = AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("36", "  "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
            finding.Condition.Should().Be("Sau rang");
        }

        // UTCID06 (A): the examination is locked
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenExaminationLocked()
        {
            AddFinding(31, "36", "Sau rang");
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // OZ-EXAM-29 DeleteToothFinding
    [Trait("Tab", "OZ-EXAM-29")]
    public class DeleteToothFindingTests : ToothFindingTestBase
    {
        // UTCID01 (N): the finding is removed, the others stay
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldRemoveFinding_AndKeepOthers()
        {
            var finding = AddFinding(31, "36", "Sau rang");
            AddFinding(32, "46", "Mat rang");

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            result.Should().ContainSingle().Which.Id.Should().Be(32);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(finding), Times.Once);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): removing the only finding leaves an empty list
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldReturnEmpty_WhenOnlyFindingRemoved()
        {
            AddFinding(31, "36", "Sau rang");

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            result.Should().BeEmpty();
        }

        // UTCID03 (A): the finding is not on this examination
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            AddFinding(31, "36", "Sau rang");

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.IsAny<ExaminationToothFinding>()), Times.Never);
        }

        // UTCID04 (A): the examination is locked
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenExaminationLocked()
        {
            AddFinding(31, "36", "Sau rang");
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.IsAny<ExaminationToothFinding>()), Times.Never);
        }
    }
}
