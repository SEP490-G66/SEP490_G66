using FluentAssertions;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // The order of an examination: symptoms first, then the condition of the teeth, then a diagnosis naming its teeth
    [Trait("Tab", "OZ-EXAM-17")]
    public class ClinicalOrderTests : ExaminationWorkTestBase
    {
        private void RecordSymptoms() => _exam.ClinicalNotes = "Ê buốt răng 36 khi ăn lạnh";

        private ExaminationToothFinding RecordTooth(long id, string tooth)
        {
            var finding = new ExaminationToothFinding { Id = id, ExaminationId = ExaminationId, ToothNumber = tooth, Condition = "Sâu răng" };
            _exam.ToothFindings.Add(finding);
            return finding;
        }

        private ClinicalDiagnosis Diagnosed(string teeth)
        {
            var diagnosis = new ClinicalDiagnosis { Id = 21, ExaminationId = ExaminationId, DiagnosisCode = "K02.1", DiagnosisName = "Sau rang", Teeth = teeth, IsPrimary = true };
            _exam.Diagnoses.Add(diagnosis);
            return diagnosis;
        }

        private static SaveDiagnosisRequest Diagnosis(params string[] teeth) =>
            new() { DiagnosisCode = "K02.1", DiagnosisName = "Sau rang", Teeth = teeth.ToList() };

        private static SaveToothFindingRequest Finding(string tooth) => new() { ToothNumber = tooth, Condition = "Sâu răng" };

#if !REPORT_TESTS
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenSymptomsNotRecorded()
        {
            RecordTooth(31, "36");

            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis("36"));

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.SymptomsRequiredForDiagnosis);
            _exam.Diagnoses.Should().BeEmpty();
        }
#endif

#if !REPORT_TESTS
        // symptom labels count as symptoms too
        [Fact]
        public async Task AddDiagnosisAsync_ShouldAccept_SymptomLabels()
        {
            _exam.Symptoms = "[\"Ê buốt\"]";
            RecordTooth(31, "36");

            await _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis("36"));

            _exam.Diagnoses.Should().ContainSingle();
        }
#endif

#if !REPORT_TESTS
        // a visit for a session of a plan: the symptoms were taken when the plan was made
        [Fact]
        public async Task AddDiagnosisAsync_ShouldNotNeedSymptoms_InPlanSessionVisit()
        {
            _exam.Appointment.TreatmentPlanStageId = 7;
            RecordTooth(31, "36");

            await _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis("36"));

            _exam.Diagnoses.Should().ContainSingle();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenNoToothRecorded()
        {
            RecordSymptoms();

            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis("36"));

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.ToothFindingRequiredForDiagnosis);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenNoTeethChosen()
        {
            RecordSymptoms();
            RecordTooth(31, "36");

            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis());

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.DiagnosisTeethRequired);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenToothHasNoRecordedCondition()
        {
            RecordSymptoms();
            RecordTooth(31, "36");

            var act = () => _service.AddDiagnosisAsync(DoctorUserId, ExaminationId, Diagnosis("36", "46"));

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.DiagnosisToothNotRecorded);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UpdateDiagnosisAsync_ShouldThrow_WhenTeethRemoved()
        {
            RecordSymptoms();
            RecordTooth(31, "36");
            Diagnosed("36");

            var act = () => _service.UpdateDiagnosisAsync(DoctorUserId, ExaminationId, 21, Diagnosis());

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.DiagnosisTeethRequired);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldThrow_WhenToothIsDiagnosed()
        {
            RecordSymptoms();
            RecordTooth(31, "36");
            Diagnosed("36");

            var act = () => _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.ToothFindingUsedByDiagnosis);
            _exam.ToothFindings.Should().ContainSingle();
        }
#endif

#if !REPORT_TESTS
        // another finding of the same tooth still backs the diagnosis
        [Fact]
        public async Task DeleteToothFindingAsync_ShouldRemove_WhenToothStillRecorded()
        {
            RecordSymptoms();
            RecordTooth(31, "36");
            RecordTooth(32, "36");
            Diagnosed("36");

            var result = await _service.DeleteToothFindingAsync(DoctorUserId, ExaminationId, 31);

            result.Should().ContainSingle();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UpdateToothFindingAsync_ShouldThrow_WhenDiagnosedToothMoved()
        {
            RecordSymptoms();
            RecordTooth(31, "36");
            Diagnosed("36");

            var act = () => _service.UpdateToothFindingAsync(DoctorUserId, ExaminationId, 31, Finding("46"));

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.ToothFindingUsedByDiagnosis);
        }
#endif
    }
}
