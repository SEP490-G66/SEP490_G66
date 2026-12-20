using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // DeletePrescription
    [Trait("Tab", "OZ-EXAM-14")]
    public class DeletePrescriptionTests : PrescriptionTestBase
    {
        // the draft prescription is removed
        // OZ-EXAM-14 DeletePrescription UTC037
        [Fact]
        public async Task DeletePrescriptionAsync_ShouldRemoveDraft()
        {
            WithDraft();

            var result = await _service.DeletePrescriptionAsync(DoctorUserId, ExaminationId);

            result.Items.Should().BeEmpty();
            _exam.Prescriptions.Should().BeEmpty();
            _examinationRepoMock.Verify(r => r.RemovePrescription(It.Is<Prescription>(x => x.Id == 5)), Times.Once);
        }

        // no prescription is not an error
        // OZ-EXAM-14 DeletePrescription UTC038
        [Fact]
        public async Task DeletePrescriptionAsync_ShouldDoNothing_WhenNone()
        {
            var result = await _service.DeletePrescriptionAsync(DoctorUserId, ExaminationId);

            result.Id.Should().Be(0);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // a finalized prescription must be reopened first
        // OZ-EXAM-14 DeletePrescription UTC039
        [Fact]
        public async Task DeletePrescriptionAsync_ShouldThrow_WhenFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var act = () => _service.DeletePrescriptionAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }
    }

    // FinalizePrescription
    [Trait("Tab", "OZ-EXAM-15")]
    public class FinalizePrescriptionTests : PrescriptionTestBase
    {
        // the draft becomes final
        // OZ-EXAM-15 FinalizePrescription UTC040
        [Fact]
        public async Task FinalizePrescriptionAsync_ShouldFinalizeDraft()
        {
            var prescription = WithDraft();

            var result = await _service.FinalizePrescriptionAsync(DoctorUserId, ExaminationId);

            prescription.Status.Should().Be(PrescriptionConstants.Finalized);
            result.Status.Should().Be(PrescriptionConstants.Finalized);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // no prescription to finalize
        // OZ-EXAM-15 FinalizePrescription UTC041
        [Fact]
        public async Task FinalizePrescriptionAsync_ShouldThrow_WhenNoPrescription()
        {
            var act = () => _service.FinalizePrescriptionAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionNothingToFinalize);
        }

        // a prescription with no medication
        // OZ-EXAM-15 FinalizePrescription UTC042
        [Fact]
        public async Task FinalizePrescriptionAsync_ShouldThrow_WhenNoMedication()
        {
            WithDraft().Items.Clear();

            var act = () => _service.FinalizePrescriptionAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionNothingToFinalize);
        }

        // finalizing twice changes nothing
        // OZ-EXAM-15 FinalizePrescription UTC043
        [Fact]
        public async Task FinalizePrescriptionAsync_ShouldDoNothing_WhenAlreadyFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var result = await _service.FinalizePrescriptionAsync(DoctorUserId, ExaminationId);

            result.Status.Should().Be(PrescriptionConstants.Finalized);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // a locked examination
        // OZ-EXAM-15 FinalizePrescription UTC044
        [Fact]
        public async Task FinalizePrescriptionAsync_ShouldThrow_WhenLocked()
        {
            WithDraft();
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.FinalizePrescriptionAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // ReopenPrescription
    [Trait("Tab", "OZ-EXAM-16")]
    public class ReopenPrescriptionTests : PrescriptionTestBase
    {
        // a final prescription goes back to draft
        // OZ-EXAM-16 ReopenPrescription UTC045
        [Fact]
        public async Task ReopenPrescriptionAsync_ShouldReturnToDraft()
        {
            var prescription = WithDraft(PrescriptionConstants.Finalized);

            var result = await _service.ReopenPrescriptionAsync(DoctorUserId, ExaminationId);

            prescription.Status.Should().Be(PrescriptionConstants.Draft);
            result.Status.Should().Be(PrescriptionConstants.Draft);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // a draft stays draft with nothing saved
        // OZ-EXAM-16 ReopenPrescription UTC046
        [Fact]
        public async Task ReopenPrescriptionAsync_ShouldDoNothing_WhenAlreadyDraft()
        {
            WithDraft();

            await _service.ReopenPrescriptionAsync(DoctorUserId, ExaminationId);

            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // a locked examination
        // OZ-EXAM-16 ReopenPrescription UTC047
        [Fact]
        public async Task ReopenPrescriptionAsync_ShouldThrow_WhenLocked()
        {
            WithDraft(PrescriptionConstants.Finalized);
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.ReopenPrescriptionAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // A diagnosis already on the examination: caries (Id 21, primary)
    public abstract class DiagnosisTestBase : ExaminationWorkTestBase
    {
        // The doctor asked about the symptoms and recorded tooth 36 before diagnosing
        protected DiagnosisTestBase()
        {
            _exam.ClinicalNotes = "Ê buốt răng 36 khi ăn lạnh";
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 31, ExaminationId = ExaminationId, ToothNumber = "36", Condition = "Sâu răng" });
        }

        protected ClinicalDiagnosis WithCaries()
        {
            var diagnosis = new ClinicalDiagnosis
            {
                Id = 21,
                ExaminationId = ExaminationId,
                DiagnosisCode = "K02.1",
                DiagnosisName = "Sau rang",
                IsPrimary = true,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5)
            };
            _exam.Diagnoses.Add(diagnosis);
            return diagnosis;
        }

        protected static SaveDiagnosisRequest Diagnosis(string? name = "Viem nuou", string? code = "k05.1", string? description = null, bool isPrimary = false,
            List<string>? teeth = null) => new()
        {
            DiagnosisName = name,
            DiagnosisCode = code,
            Description = description,
            IsPrimary = isPrimary,
            Teeth = teeth ?? new List<string> { "36" }
        };
    }

    // AddDiagnosis
    [Trait("Tab", "OZ-EXAM-17")]
    public class AddDiagnosisTests : DiagnosisTestBase
    {
        // the first diagnosis is primary and its code is upper-cased
        // OZ-EXAM-17 AddDiagnosis UTC048
        [Fact]
        public async Task AddDiagnosisAsync_ShouldMakeFirstDiagnosisPrimary()
        {
            var result = await _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis(name: " Viem nuou "));

            var diagnosis = _exam.Diagnoses.Single();
            diagnosis.IsPrimary.Should().BeTrue();
            diagnosis.DiagnosisName.Should().Be("Viem nuou");
            diagnosis.DiagnosisCode.Should().Be("K05.1");
            diagnosis.DiagnosedByDoctorId.Should().Be(DoctorId);
            result.Should().ContainSingle();
        }

        // a new primary diagnosis takes over from the old one
        // OZ-EXAM-17 AddDiagnosis UTC049
        [Fact]
        public async Task AddDiagnosisAsync_ShouldMovePrimary_WhenAskedPrimary()
        {
            var caries = WithCaries();

            await _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis(isPrimary: true));

            caries.IsPrimary.Should().BeFalse();
            _exam.Diagnoses.Single(x => x.DiagnosisName == "Viem nuou").IsPrimary.Should().BeTrue();
        }

        // a second diagnosis not marked primary is secondary
        // OZ-EXAM-17 AddDiagnosis UTC050
        [Fact]
        public async Task AddDiagnosisAsync_ShouldAddSecondary_WhenNotPrimary()
        {
            var caries = WithCaries();

            var result = await _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis());

            result.Should().HaveCount(2);
            caries.IsPrimary.Should().BeTrue();
            _exam.Diagnoses.Single(x => x.DiagnosisName == "Viem nuou").IsPrimary.Should().BeFalse();
        }

        // no diagnosis name
        // OZ-EXAM-17 AddDiagnosis UTC051
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenNameMissing()
        {
            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis(name: "  "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisNameRequired);
        }

        // a name one character over the limit
        // OZ-EXAM-17 AddDiagnosis UTC052
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenNameTooLong()
        {
            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId,
                Diagnosis(name: new string('a', ExaminationConstants.DiagnosisNameMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisNameTooLong);
        }

        // a code one character over the limit
        // OZ-EXAM-17 AddDiagnosis UTC053
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenCodeTooLong()
        {
            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId,
                Diagnosis(code: new string('K', ExaminationConstants.DiagnosisCodeMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisCodeTooLong);
        }

        // a description one character over the limit
        // OZ-EXAM-17 AddDiagnosis UTC054
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenDescriptionTooLong()
        {
            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId,
                Diagnosis(description: new string('a', ExaminationConstants.DiagnosisDescriptionMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisDescriptionTooLong);
        }

        // a locked examination
        // OZ-EXAM-17 AddDiagnosis UTC055
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // UpdateDiagnosis
    [Trait("Tab", "OZ-EXAM-18")]
    public class UpdateDiagnosisTests : DiagnosisTestBase
    {
        // the diagnosis is changed
        // OZ-EXAM-18 UpdateDiagnosis UTC056
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldChangeDiagnosis()
        {
            var caries = WithCaries();

            await _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 21, Diagnosis(description: "Nuou do", isPrimary: true));

            caries.DiagnosisName.Should().Be("Viem nuou");
            caries.DiagnosisCode.Should().Be("K05.1");
            caries.Description.Should().Be("Nuou do");
            caries.IsPrimary.Should().BeTrue();
        }

        // unmarking the only diagnosis keeps it primary
        // OZ-EXAM-18 UpdateDiagnosis UTC057
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldKeepPrimary_WhenOnlyDiagnosisUnmarked()
        {
            var caries = WithCaries();

            await _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 21, Diagnosis(isPrimary: false));

            caries.IsPrimary.Should().BeTrue();
        }

        // marking another diagnosis primary unmarks the old one
        // OZ-EXAM-18 UpdateDiagnosis UTC058
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldMovePrimary_WhenOtherMarked()
        {
            var caries = WithCaries();
            var gum = new ClinicalDiagnosis { Id = 22, ExaminationId = ExaminationId, DiagnosisName = "Viem nuou", CreatedAt = DateTimeOffset.UtcNow };
            _exam.Diagnoses.Add(gum);

            await _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 22, Diagnosis(isPrimary: true));

            caries.IsPrimary.Should().BeFalse();
            gum.IsPrimary.Should().BeTrue();
        }

        // the diagnosis is not in this examination
        // OZ-EXAM-18 UpdateDiagnosis UTC059
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldThrow_WhenNotFound()
        {
            WithCaries();

            var act = () => _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 99, Diagnosis());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisNotFound);
        }

        // no diagnosis name
        // OZ-EXAM-18 UpdateDiagnosis UTC060
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldThrow_WhenNameMissing()
        {
            WithCaries();

            var act = () => _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 21, Diagnosis(name: null));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.DiagnosisNameRequired);
        }
    }
}
