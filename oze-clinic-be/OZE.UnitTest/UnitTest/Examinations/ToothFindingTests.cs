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

    // GetToothFindings
    [Trait("Tab", "OZ-EXAM-26")]
    public class GetToothFindingsTests : ToothFindingTestBase
    {
        // the findings come back ordered by tooth number
        // OZ-EXAM-26 GetToothFindings UTC074
        // [UTC074] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has 3 tooth findings
        // Input: ExaminationId=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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

        // no finding recorded yet
        // OZ-EXAM-26 GetToothFindings UTC075
        // [UTC075] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetToothFindingsAsync_ShouldReturnEmpty_WhenNoFinding()
        {
            var result = await _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            result.Should().BeEmpty();
        }

        // the examination does not exist
        // OZ-EXAM-26 GetToothFindings UTC076
        // [UTC076] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 999 does not exist
        // Input: ExaminationId=999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Examination not found"
        [Fact]
        public async Task GetToothFindingsAsync_ShouldThrow_WhenExaminationNotFound()
        {
            var act = () => _service.GetToothFindingsAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
        }

        // another doctor's examination
        // OZ-EXAM-26 GetToothFindings UTC077
        // [UTC077] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 belongs to another doctor
        // Input: ExaminationId=200
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only work on the examinations you are performing"
        [Fact]
        public async Task GetToothFindingsAsync_ShouldThrow_WhenNotExaminingDoctor()
        {
            _exam.DoctorId = 99;

            var act = () => _service.GetToothFindingsAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NotExaminingDoctor);
        }
    }

    // AddToothFinding
    [Trait("Tab", "OZ-EXAM-27")]
    public class AddToothFindingTests : ToothFindingTestBase
    {
        // values are trimmed, surfaces upper-cased, de-duplicated and kept in M, O, D, B, L order
        // OZ-EXAM-27 AddToothFinding UTC078
        // [UTC078] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber=" 36 "
        //   Condition=" Sau rang "
        //   Surfaces="o", " m ", "O", ""
        //   Notes=" Sau nga "
        //   IsReplaced=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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

        // a number outside the FDI chart
        // OZ-EXAM-27 AddToothFinding UTC079
        // [UTC079] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber="99"
        //   Condition="Sau rang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The tooth number is not valid. Use the FDI number, for example 46"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenToothNumberInvalid()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("99"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            _exam.ToothFindings.Should().BeEmpty();
        }

        // the condition is blank
        // OZ-EXAM-27 AddToothFinding UTC080
        // [UTC080] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber="36"
        //   Condition="   "
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter the tooth condition"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenConditionMissing()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", "   "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
        }

        // condition of 100 characters is accepted, 101 is refused
        // OZ-EXAM-27 AddToothFinding UTC081
        // [UTC081] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber="36"
        //   Condition=101 characters (100 is accepted)
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The tooth condition is too long"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenConditionTooLong()
        {
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", new string('a', ExaminationConstants.ToothFindingConditionMaxLength)));

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding("36", new string('a', ExaminationConstants.ToothFindingConditionMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // notes of 500 characters are accepted, 501 are refused
        // OZ-EXAM-27 AddToothFinding UTC082
        // [UTC082] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber="36"
        //   Condition="Sau rang"
        //   Notes=501 characters (500 is accepted)
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The tooth notes are too long"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenNotesTooLong()
        {
            await _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(notes: new string('a', DentalChartConstants.NotesMaxLength)));

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(notes: new string('a', DentalChartConstants.NotesMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNotesTooLong);
            _exam.ToothFindings.Should().ContainSingle();
        }

        // a surface outside M, O, D, B, L
        // OZ-EXAM-27 AddToothFinding UTC083
        // [UTC083] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no tooth finding
        // Input: ExaminationId=200
        //   ToothNumber="36"
        //   Condition="Sau rang"
        //   Surfaces="O", "X"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Tooth surfaces must be M, O, D, B or L"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenSurfaceInvalid()
        {
            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding(surfaces: new List<string> { "O", "X" }));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingSurfaceInvalid);
        }

        // the examination is locked
        // OZ-EXAM-27 AddToothFinding UTC084
        // [UTC084] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 is locked
        // Input: ExaminationId=200
        //   ToothNumber="36"
        //   Condition="Sau rang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This examination is already completed and locked, it can no longer be edited"
        [Fact]
        public async Task AddToothFindingAsync_ShouldThrow_WhenExaminationLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.AddToothFindingAsync(DoctorUserId, ExaminationId, Finding());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // UpdateToothFinding
    [Trait("Tab", "OZ-EXAM-28")]
    public class UpdateToothFindingTests : ToothFindingTestBase
    {
        // every field of the finding is replaced with the cleaned values
        // OZ-EXAM-28 UpdateToothFinding UTC085
        // [UTC085] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=31
        //   ToothNumber="37"
        //   Condition=" Viem tuy "
        //   Surfaces="d", "b"
        //   Notes=" Dau nhieu "
        //   IsReplaced=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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

        // empty surfaces and no notes clear the old values
        // OZ-EXAM-28 UpdateToothFinding UTC086
        // [UTC086] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 on tooth 36 has notes
        // Input: ExaminationId=200
        //   FindingId=31
        //   ToothNumber="36"
        //   Condition="Sau rang"
        //   Surfaces=empty
        //   Notes=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldClearSurfacesAndNotes()
        {
            var finding = AddFinding(31, "36", "Sau rang", "O", "Cu");

            await _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("36", "Sau rang", new List<string>(), null));

            finding.Surfaces.Should().BeNull();
            finding.Notes.Should().BeNull();
        }

        // the finding is not on this examination
        // OZ-EXAM-28 UpdateToothFinding UTC087
        // [UTC087] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=99
        //   ToothNumber="36"
        //   Condition="Sau rang"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Tooth finding not found"
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 99, Finding());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
        }

        // the new tooth number is not on the FDI chart
        // OZ-EXAM-28 UpdateToothFinding UTC088
        // [UTC088] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=31
        //   ToothNumber="99"
        //   Condition="Sau rang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The tooth number is not valid. Use the FDI number, for example 46"
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenToothNumberInvalid()
        {
            var finding = AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("99"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            finding.ToothNumber.Should().Be("36");
        }

        // the condition is blank
        // OZ-EXAM-28 UpdateToothFinding UTC089
        // [UTC089] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=31
        //   ToothNumber="36"
        //   Condition="  "
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter the tooth condition"
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenConditionMissing()
        {
            var finding = AddFinding(31, "36", "Sau rang");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("36", "  "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
            finding.Condition.Should().Be("Sau rang");
        }

        // the examination is locked
        // OZ-EXAM-28 UpdateToothFinding UTC090
        // [UTC090] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 is locked
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=31
        //   ToothNumber="36"
        //   Condition="Sau rang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This examination is already completed and locked, it can no longer be edited"
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenExaminationLocked()
        {
            AddFinding(31, "36", "Sau rang");
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // DeleteToothFinding
    [Trait("Tab", "OZ-EXAM-29")]
    public class DeleteToothFindingTests : ToothFindingTestBase
    {
        // the finding is removed, the others stay
        // OZ-EXAM-29 DeleteToothFinding UTC091
        // [UTC091] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has tooth findings 31 and 32
        // Input: ExaminationId=200
        //   FindingId=31
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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

        // removing the only finding leaves an empty list
        // OZ-EXAM-29 DeleteToothFinding UTC092
        // [UTC092] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is the only one
        // Input: ExaminationId=200
        //   FindingId=31
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldReturnEmpty_WhenOnlyFindingRemoved()
        {
            AddFinding(31, "36", "Sau rang");

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            result.Should().BeEmpty();
        }

        // the finding is not on this examination
        // OZ-EXAM-29 DeleteToothFinding UTC093
        // [UTC093] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=99
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Tooth finding not found"
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenFindingNotFound()
        {
            AddFinding(31, "36", "Sau rang");

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ToothFindingNotFound);
            _examinationRepoMock.Verify(r => r.RemoveToothFinding(It.IsAny<ExaminationToothFinding>()), Times.Never);
        }

        // the examination is locked
        // OZ-EXAM-29 DeleteToothFinding UTC094
        // [UTC094] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 is locked
        //   Tooth finding 31 is on tooth 36
        // Input: ExaminationId=200
        //   FindingId=31
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This examination is already completed and locked, it can no longer be edited"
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
