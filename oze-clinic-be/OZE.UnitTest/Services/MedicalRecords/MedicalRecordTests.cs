using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.MedicalRecords
{
    // Doctor 5 ("doctor-user") who has treated patient 3
    public abstract class MedicalRecordTestBase
    {
        protected const string DoctorUserId = "doctor-user";
        protected const int PatientId = 3;
        protected readonly Mock<IMedicalRecordRepository> _repo = new();
        protected readonly Mock<IStaffRepository> _staffRepo = new();
        protected readonly MedicalRecordService _service;

        protected MedicalRecordTestBase()
        {
            _service = new MedicalRecordService(_repo.Object, _staffRepo.Object);
            _staffRepo.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _repo.Setup(r => r.HasDoctorAccessAsync(5, PatientId)).ReturnsAsync(true);
        }

        protected static Examination Exam(long id) => new()
        {
            Id = id,
            PatientId = PatientId,
            ChiefComplaint = "Dau rang",
            ExaminationStatus = ExaminationConstants.Locked,
            Appointment = new Appointment { AppointmentDate = new DateOnly(2026, 11, 10) },
            Doctor = new StaffProfile { Id = 5, FullName = "BS. Nguyen Van A" }
        };
    }

    // OZ-MR-01 GetPatientRecord
    [Trait("Tab", "OZ-MR-01")]
    public class GetPatientRecordTests : MedicalRecordTestBase
    {
        public GetPatientRecordTests()
        {
            _repo.Setup(r => r.GetPatientAsync(PatientId)).ReturnsAsync(new Patient { Id = PatientId, PatientCode = "BN-03", FullName = "Lan Nguyen" });
            _repo.Setup(r => r.GetActiveMedicalProfilesAsync(PatientId)).ReturnsAsync(new List<PatientMedicalProfile>());
            _repo.Setup(r => r.GetExaminationsAsync(PatientId)).ReturnsAsync(new List<Examination>());
        }

        // UTCID01 (N): the record shows allergies and past visits with the primary diagnosis and follow-up
        [Fact]
        public async Task GetPatientRecordAsync_ShouldReturnRecord()
        {
            var exam = Exam(200);
            exam.FollowUpDate = new DateOnly(2026, 11, 24);
            exam.Diagnoses.Add(new ClinicalDiagnosis { DiagnosisName = "Sau rang", IsPrimary = true });
            _repo.Setup(r => r.GetActiveMedicalProfilesAsync(PatientId)).ReturnsAsync(new List<PatientMedicalProfile>
            {
                new() { Id = 1, RecordType = "Allergy", Title = "Di ung penicillin" }
            });
            _repo.Setup(r => r.GetExaminationsAsync(PatientId)).ReturnsAsync(new List<Examination> { exam });

            var result = await _service.GetPatientRecordAsync(DoctorUserId, PatientId);

            result.PatientCode.Should().Be("BN-03");
            result.MedicalProfiles.Should().ContainSingle(x => x.Title == "Di ung penicillin");
            var visit = result.Examinations.Single();
            visit.PrimaryDiagnosis.Should().Be("Sau rang");
            visit.DoctorName.Should().Be("BS. Nguyen Van A");
            visit.NextAppointmentText.Should().Be("Tái khám ngày 24/11/2026 · chưa xác nhận");
        }

        // UTCID06 (N): each visit of the record lists its addenda (author, time, content), oldest first
        [Fact]
        public async Task GetPatientRecordAsync_ShouldListAddendaOfEachVisit()
        {
            var exam = Exam(200);
            exam.Addenda.Add(new ClinicalRecordAddendum { Id = 1, AddendumType = "Addition", Content = "Bo sung", CreatedByDoctorId = 5, CreatedAt = new DateTimeOffset(2026, 11, 11, 8, 0, 0, TimeSpan.Zero), CreatedByDoctor = new StaffProfile { Id = 5, FullName = "BS. Nguyen Van A" } });
            _repo.Setup(r => r.GetExaminationsAsync(PatientId)).ReturnsAsync(new List<Examination> { exam });

            var result = await _service.GetPatientRecordAsync(DoctorUserId, PatientId);

            var addendum = result.Examinations.Single().Addenda.Single();
            addendum.Content.Should().Be("Bo sung");
            addendum.CreatedByDoctorName.Should().Be("BS. Nguyen Van A");
            addendum.CreatedAt.Should().Be(new DateTimeOffset(2026, 11, 11, 8, 0, 0, TimeSpan.Zero));
        }

        // UTCID02 (B): a new patient with no visit
        [Fact]
        public async Task GetPatientRecordAsync_ShouldReturnEmptyHistory_WhenNoVisit()
        {
            var result = await _service.GetPatientRecordAsync(DoctorUserId, PatientId);

            result.Examinations.Should().BeEmpty();
            result.MedicalProfiles.Should().BeEmpty();
        }

        // UTCID03 (A): the patient does not exist
        [Fact]
        public async Task GetPatientRecordAsync_ShouldThrow_WhenPatientNotFound()
        {
            var act = () => _service.GetPatientRecordAsync(DoctorUserId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.PatientNotFound);
        }

        // UTCID04 (A): the user has no doctor profile
        [Fact]
        public async Task GetPatientRecordAsync_ShouldThrow_WhenDoctorNotFound()
        {
            var act = () => _service.GetPatientRecordAsync("unknown-user", PatientId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.DoctorNotFound);
        }

        // UTCID05 (A): a doctor who never treated the patient
        [Fact]
        public async Task GetPatientRecordAsync_ShouldThrow_WhenNoAccess()
        {
            _repo.Setup(r => r.HasDoctorAccessAsync(5, PatientId)).ReturnsAsync(false);

            var act = () => _service.GetPatientRecordAsync(DoctorUserId, PatientId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.AccessDenied);
        }
    }

    // OZ-MR-02 GetExamDetail
    [Trait("Tab", "OZ-MR-02")]
    public class GetExamDetailTests : MedicalRecordTestBase
    {
        // UTCID01 (N): the detail lists the primary diagnosis first, medications in order, and shows only the reviewed images
        [Fact]
        public async Task GetExaminationDetailAsync_ShouldReturnDetail()
        {
            var exam = Exam(200);
            exam.Diagnoses.Add(new ClinicalDiagnosis { Id = 2, DiagnosisName = "Viem nuou" });
            exam.Diagnoses.Add(new ClinicalDiagnosis { Id = 1, DiagnosisName = "Sau rang", IsPrimary = true });
            var prescription = new Prescription { Id = 5, Status = PrescriptionConstants.Finalized };
            prescription.Items.Add(new PrescriptionItem { Id = 2, MedicationName = "Paracetamol", SortOrder = 2 });
            prescription.Items.Add(new PrescriptionItem { Id = 1, MedicationName = "Amoxicillin", SortOrder = 1 });
            exam.Prescriptions.Add(prescription);
            var imaging = new ImagingRequest { ImagingType = "Panorama", TargetArea = "Full arch" };
            imaging.Results.Add(new ImagingResult { Id = 1, FileName = "ok.jpg", ReviewStatus = MedicalRecordConstants.ReviewedImageStatus, CreatedAt = DateTimeOffset.UtcNow });
            imaging.Results.Add(new ImagingResult { Id = 2, FileName = "blur.jpg", ReviewStatus = MedicalRecordConstants.RejectedImageStatus, CreatedAt = DateTimeOffset.UtcNow });
            imaging.Results.Add(new ImagingResult { Id = 3, FileName = "new.jpg", ReviewStatus = MedicalRecordConstants.PendingImageStatus, CreatedAt = DateTimeOffset.UtcNow });
            exam.ImagingRequests.Add(imaging);
            _repo.Setup(r => r.GetExaminationDetailAsync(200)).ReturnsAsync(exam);

            var result = await _service.GetExaminationDetailAsync(DoctorUserId, 200);

            result.Diagnoses.Select(x => x.DiagnosisName).Should().Equal("Sau rang", "Viem nuou");
            result.Prescriptions.Single().Items.Select(x => x.MedicationName).Should().Equal("Amoxicillin", "Paracetamol");
            result.Images.Should().ContainSingle().Which.FileName.Should().Be("ok.jpg");
        }

        // UTCID05 (N): the detail shows the services, the sessions done in the visit with their procedures, and the addenda
        [Fact]
        public async Task GetExaminationDetailAsync_ShouldReturnSessionsAndAddenda()
        {
            var exam = Exam(200);
            exam.AppointmentId = 70;
            exam.Appointment.ServiceItems.Add(new AppointmentServiceItem { Id = 1, Service = new Service { ServiceName = "Tram rang" }, Variant = new ServiceVariant { VariantName = "Composite" } });
            exam.Diagnoses.Add(new ClinicalDiagnosis { Id = 1, DiagnosisName = "Sau rang", Teeth = "16,17", IsPrimary = true });
            exam.Addenda.Add(new ClinicalRecordAddendum { Id = 2, AddendumType = "Addition", Content = "Sau", CreatedAt = new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero), CreatedByDoctor = new StaffProfile { FullName = "BS. A" } });
            exam.Addenda.Add(new ClinicalRecordAddendum { Id = 1, AddendumType = "Addition", Content = "Truoc", CreatedAt = new DateTimeOffset(2026, 11, 11, 8, 0, 0, TimeSpan.Zero), CreatedByDoctor = new StaffProfile { FullName = "BS. A" } });
            var stage = new TreatmentPlanStage
            {
                Id = 9, TreatmentPlanId = 4, StageNumber = 1, StageName = "Tram", StageStatus = TreatmentPlanConstants.StageStatus.Completed,
                Result = "On dinh", TreatmentPlan = new TreatmentPlan { Id = 4, PlanName = "Tram rang" }
            };
            stage.Procedures.Add(new TreatmentStageProcedure { Id = 2, Name = "Tram composite", Unit = "Răng", Quantity = 2, SortOrder = 2 });
            stage.Procedures.Add(new TreatmentStageProcedure { Id = 1, Name = "Gay te", Unit = "Lần", Quantity = 1, SortOrder = 1 });
            _repo.Setup(r => r.GetExaminationDetailAsync(200)).ReturnsAsync(exam);
            _repo.Setup(r => r.GetSessionsOfVisitAsync(70)).ReturnsAsync(new List<TreatmentPlanStage> { stage });

            var result = await _service.GetExaminationDetailAsync(DoctorUserId, 200);

            result.Services.Should().Equal("Tram rang · Composite");
            result.Diagnoses.Single().Teeth.Should().Equal("16", "17");
            var session = result.Sessions.Single();
            session.PlanName.Should().Be("Tram rang");
            session.Procedures.Select(x => x.Name).Should().Equal("Gay te", "Tram composite");
            session.Result.Should().Be("On dinh");
            result.Addenda.Select(x => x.Content).Should().Equal("Truoc", "Sau");
            result.Addenda.First().CreatedByDoctorName.Should().Be("BS. A");
        }

        // UTCID02 (B): an examination with nothing recorded yet
        [Fact]
        public async Task GetExaminationDetailAsync_ShouldReturnEmptyLists_WhenNothingRecorded()
        {
            _repo.Setup(r => r.GetExaminationDetailAsync(200)).ReturnsAsync(Exam(200));

            var result = await _service.GetExaminationDetailAsync(DoctorUserId, 200);

            result.Diagnoses.Should().BeEmpty();
            result.Prescriptions.Should().BeEmpty();
            result.Images.Should().BeEmpty();
        }

        // UTCID03 (A): the examination does not exist
        [Fact]
        public async Task GetExaminationDetailAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.GetExaminationDetailAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
        }

        // UTCID04 (A): a doctor who never treated the patient
        [Fact]
        public async Task GetExaminationDetailAsync_ShouldThrow_WhenNoAccess()
        {
            _repo.Setup(r => r.GetExaminationDetailAsync(200)).ReturnsAsync(Exam(200));
            _repo.Setup(r => r.HasDoctorAccessAsync(5, PatientId)).ReturnsAsync(false);

            var act = () => _service.GetExaminationDetailAsync(DoctorUserId, 200);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.AccessDenied);
        }
    }

    // OZ-MR-06 GetMyMedicalBook: what the book shows of a treatment session
    [Trait("Tab", "OZ-MR-06")]
    public class MedicalBookSessionTests
    {
        private const string PatientUserId = "patient-user";
        private readonly Mock<IMedicalRecordRepository> _repo = new();
        private readonly MedicalRecordService _service;

        public MedicalBookSessionTests()
        {
            _service = new MedicalRecordService(_repo.Object, new Mock<IStaffRepository>().Object);
            _repo.Setup(r => r.GetPatientByUserIdAsync(PatientUserId, It.IsAny<CancellationToken>())).ReturnsAsync(new Patient { Id = 3, UserId = PatientUserId });
            _repo.Setup(r => r.GetFinishedExaminationsForBookAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(new List<Examination>());
            _repo.Setup(r => r.GetActiveMedicalProfilesAsync(3)).ReturnsAsync(new List<PatientMedicalProfile>());
        }

        private void PlanWith(params TreatmentPlanStage[] stages) =>
            _repo.Setup(r => r.GetTreatmentPlansForBookAsync(3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<TreatmentPlan> { new() { Id = 33, PatientId = 3, Status = TreatmentPlanConstants.InProgress, Stages = stages.ToList() } });

        // UTCID01 (N): one line per procedure (a comma in its name stays), then the result, then the doctor's note
        [Fact]
        public async Task GetMyMedicalBookAsync_ShouldListProceduresResultAndNote()
        {
            var stage = new TreatmentPlanStage { Id = 65, StageNumber = 1, Result = "Tram kin", Notes = "Theo doi e buot" };
            stage.Procedures.Add(new TreatmentStageProcedure { SortOrder = 2, Name = "Chup phim", Unit = "Phim", Quantity = 1 });
            stage.Procedures.Add(new TreatmentStageProcedure { SortOrder = 1, Name = "Tram mat nhai, xa", Description = "Han r37", Unit = "Răng", Quantity = 2, UnitPrice = 320000 });
            PlanWith(stage);

            var book = await _service.GetMyMedicalBookAsync(PatientUserId);

            book.TreatmentPlans.Single().Stages.Single().Notes.Should().Be(
                "• Tram mat nhai, xa (Han r37) — 640.000 đ\n• Chup phim — 0 đ\nKết quả: Tram kin\nTheo doi e buot");
        }

        // UTCID02 (B): a session saved before procedures had their own table keeps its note as it was; nothing at all is null
        [Fact]
        public async Task GetMyMedicalBookAsync_ShouldKeepOldNote_AndNullWhenEmpty()
        {
            PlanWith(new TreatmentPlanStage { Id = 1, StageNumber = 1, Notes = "• Tram rang — 400.000 ₫" }, new TreatmentPlanStage { Id = 2, StageNumber = 2 });

            var stages = (await _service.GetMyMedicalBookAsync(PatientUserId)).TreatmentPlans.Single().Stages;

            stages[0].Notes.Should().Be("• Tram rang — 400.000 ₫");
            stages[1].Notes.Should().BeNull();
        }
    }

    // OZ-MR-07 Visit history order: newest first by day and then by the time of the visit, on every view of the record
    [Trait("Tab", "OZ-MR-07")]
    public class VisitHistoryOrderTests : MedicalRecordTestBase
    {
        private const string PatientUserId = "patient-user";

        public VisitHistoryOrderTests()
        {
            _repo.Setup(r => r.GetPatientAsync(PatientId)).ReturnsAsync(new Patient { Id = PatientId, PatientCode = "BN-03", FullName = "Lan Nguyen" });
            _repo.Setup(r => r.GetActiveMedicalProfilesAsync(PatientId)).ReturnsAsync(new List<PatientMedicalProfile>());
            _repo.Setup(r => r.GetPatientByUserIdAsync(PatientUserId, It.IsAny<CancellationToken>())).ReturnsAsync(new Patient { Id = PatientId, UserId = PatientUserId });
            _repo.Setup(r => r.GetTreatmentPlansForBookAsync(PatientId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<TreatmentPlan>());
        }

        // The repository gives them by day and then by when the exam was opened: the 09:00 visit was opened last
        private static List<Examination> Visits(params Examination[] extra)
        {
            var nine = Visit(1, 29, new TimeOnly(9, 0), openedUtcHour: 3);
            var nineThirty = Visit(2, 29, new TimeOnly(9, 30), openedUtcHour: 2);
            var dayBefore = Visit(3, 28, new TimeOnly(15, 0), openedUtcHour: 8);
            return extra.Concat(new[] { nine, nineThirty, dayBefore }).ToList();
        }

        private static Examination Visit(long id, int day, TimeOnly? slot, int openedUtcHour, DateTimeOffset? checkIn = null)
        {
            var exam = Exam(id);
            exam.Appointment = new Appointment { AppointmentDate = new DateOnly(2026, 11, day), TimeSlotStart = slot, CheckInAt = checkIn };
            exam.CreatedAt = new DateTimeOffset(2026, 11, day, openedUtcHour, 0, 0, TimeSpan.Zero);
            return exam;
        }

        // UTCID01 (N): two visits on 29/11 at 09:00 and 09:30: the later one first, then the day before
        [Fact]
        public async Task GetPatientRecordAsync_ShouldListSameDayVisitsLatestTimeFirst()
        {
            _repo.Setup(r => r.GetExaminationsAsync(PatientId)).ReturnsAsync(Visits());

            var result = await _service.GetPatientRecordAsync(DoctorUserId, PatientId);

            result.Examinations.Select(x => x.Id).Should().Equal(2, 1, 3);
        }

        // UTCID02 (N): the patient's book uses the same order; a walk-in (no slot) is placed by its check-in time
        [Fact]
        public async Task GetMyMedicalBookAsync_ShouldListVisitsByDayThenTime()
        {
            // Checked in at 10:00 clinic time (03:00 UTC), opened before the others
            var walkIn = Visit(4, 29, null, openedUtcHour: 1, checkIn: new DateTimeOffset(2026, 11, 29, 3, 0, 0, TimeSpan.Zero));
            _repo.Setup(r => r.GetFinishedExaminationsForBookAsync(PatientId, It.IsAny<CancellationToken>())).ReturnsAsync(Visits(walkIn));

            var book = await _service.GetMyMedicalBookAsync(PatientUserId);

            book.Examinations.Select(x => x.Id).Should().Equal(4, 2, 1, 3);
        }
    }
}
