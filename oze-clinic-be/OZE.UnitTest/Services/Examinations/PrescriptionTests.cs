using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // A draft prescription of the open examination, with one medication (Amoxicillin, line 11)
    public abstract class PrescriptionTestBase : ExaminationWorkTestBase
    {
        protected Prescription WithDraft(string status = PrescriptionConstants.Draft)
        {
            var prescription = new Prescription { Id = 5, ExaminationId = ExaminationId, Status = status };
            prescription.Items.Add(new PrescriptionItem { Id = 11, MedicationName = "Amoxicillin 500mg", Quantity = 10, SortOrder = 1 });
            _exam.Prescriptions.Add(prescription);
            return prescription;
        }

        protected static SavePrescriptionItemRequest Medication(string? name = "Paracetamol 500mg", int? quantity = 6) => new()
        {
            MedicationName = name,
            Dosage = "1 vien",
            Frequency = "2 lan/ngay",
            Duration = "3 ngay",
            Quantity = quantity,
            Instructions = "Uong sau an"
        };
    }

    // GetPrescription
    [Trait("Tab", "OZ-EXAM-09")]
    public class GetPrescriptionTests : PrescriptionTestBase
    {
        // the prescription with its medications
        // OZ-EXAM-09 GetPrescription UTC021
        [Fact]
        public async Task GetPrescriptionAsync_ShouldReturnPrescriptionWithItems()
        {
            WithDraft();

            var result = await _service.GetPrescriptionAsync(DoctorUserId, ExaminationId);

            result.Id.Should().Be(5);
            result.Items.Should().ContainSingle(x => x.MedicationName == "Amoxicillin 500mg");
        }

        // no prescription yet gives an empty draft
        // OZ-EXAM-09 GetPrescription UTC022
        [Fact]
        public async Task GetPrescriptionAsync_ShouldReturnEmptyDraft_WhenNone()
        {
            var result = await _service.GetPrescriptionAsync(DoctorUserId, ExaminationId);

            result.Id.Should().Be(0);
            result.Status.Should().Be(PrescriptionConstants.Draft);
            result.Items.Should().BeEmpty();
        }
    }

    // SavePrescriptionNotes
    [Trait("Tab", "OZ-EXAM-10")]
    public class SavePrescriptionNotesTests : PrescriptionTestBase
    {
        // the first note creates the draft prescription
        // OZ-EXAM-10 SavePrescriptionNotes UTC023
        [Fact]
        public async Task SavePrescriptionNotesAsync_ShouldCreateDraftWithNote()
        {
            var result = await _service.SavePrescriptionNotesAsync(DoctorUserId, ExaminationId, new SavePrescriptionNotesRequest { Notes = " Kieng do lanh " });

            result.Notes.Should().Be("Kieng do lanh");
            _exam.Prescriptions.Should().ContainSingle(x => x.Status == PrescriptionConstants.Draft && x.PrescribedByDoctorId == DoctorId);
        }

        // a note one character over the limit
        // OZ-EXAM-10 SavePrescriptionNotes UTC024
        [Fact]
        public async Task SavePrescriptionNotesAsync_ShouldThrow_WhenNoteTooLong()
        {
            var act = () => _service.SavePrescriptionNotesAsync(DoctorUserId, ExaminationId,
                new SavePrescriptionNotesRequest { Notes = new string('a', PrescriptionConstants.NotesMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionNotesTooLong);
        }

        // a finalized prescription must be reopened first
        // OZ-EXAM-10 SavePrescriptionNotes UTC025
        [Fact]
        public async Task SavePrescriptionNotesAsync_ShouldThrow_WhenFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var act = () => _service.SavePrescriptionNotesAsync(DoctorUserId, ExaminationId, new SavePrescriptionNotesRequest { Notes = "x" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }
    }

    // AddPrescriptionItem
    [Trait("Tab", "OZ-EXAM-11")]
    public class AddPrescriptionItemTests : PrescriptionTestBase
    {
        // a medication is added after the existing one
        // OZ-EXAM-11 AddPrescriptionItem UTC026
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldAddMedicationAtTheEnd()
        {
            var prescription = WithDraft();

            var result = await _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication());

            result.Items.Should().HaveCount(2);
            prescription.Items.Single(x => x.MedicationName == "Paracetamol 500mg").SortOrder.Should().Be(2);
        }

        // no medication name
        // OZ-EXAM-11 AddPrescriptionItem UTC027
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenNameMissing()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(name: "  "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.MedicationNameRequired);
        }

        // quantity 0 is below the minimum
        // OZ-EXAM-11 AddPrescriptionItem UTC028
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenQuantityZero()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(quantity: 0));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.QuantityInvalid);
        }

        // quantity one over the maximum
        // OZ-EXAM-11 AddPrescriptionItem UTC029
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenQuantityAboveMaximum()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(quantity: PrescriptionConstants.MaxQuantity + 1));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.QuantityInvalid);
        }

        // a finalized prescription
        // OZ-EXAM-11 AddPrescriptionItem UTC030
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }
    }

    // UpdatePrescriptionItem
    [Trait("Tab", "OZ-EXAM-12")]
    public class UpdatePrescriptionItemTests : PrescriptionTestBase
    {
        // the medication line is changed
        // OZ-EXAM-12 UpdatePrescriptionItem UTC031
        [Fact]
        public async Task UpdatePrescriptionItemAsync_ShouldChangeMedication()
        {
            var prescription = WithDraft();

            await _service.UpdatePrescriptionItemAsync(DoctorUserId, ExaminationId, 11, Medication(quantity: 20));

            var item = prescription.Items.Single();
            item.MedicationName.Should().Be("Paracetamol 500mg");
            item.Quantity.Should().Be(20);
        }

        // the line is not in this prescription
        // OZ-EXAM-12 UpdatePrescriptionItem UTC032
        [Fact]
        public async Task UpdatePrescriptionItemAsync_ShouldThrow_WhenItemNotFound()
        {
            WithDraft();

            var act = () => _service.UpdatePrescriptionItemAsync(DoctorUserId, ExaminationId, 99, Medication());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);
        }

        // a name one character over the limit
        // OZ-EXAM-12 UpdatePrescriptionItem UTC033
        [Fact]
        public async Task UpdatePrescriptionItemAsync_ShouldThrow_WhenNameTooLong()
        {
            WithDraft();

            var act = () => _service.UpdatePrescriptionItemAsync(DoctorUserId, ExaminationId, 11,
                Medication(name: new string('a', PrescriptionConstants.MedicationNameMaxLength + 1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.MedicationNameTooLong);
        }
    }

    // DeletePrescriptionItem
    [Trait("Tab", "OZ-EXAM-13")]
    public class DeletePrescriptionItemTests : PrescriptionTestBase
    {
        // the medication line is removed
        // OZ-EXAM-13 DeletePrescriptionItem UTC034
        [Fact]
        public async Task DeletePrescriptionItemAsync_ShouldRemoveLine()
        {
            var prescription = WithDraft();

            var result = await _service.DeletePrescriptionItemAsync(DoctorUserId, ExaminationId, 11);

            result.Items.Should().BeEmpty();
            prescription.Items.Should().BeEmpty();
            _examinationRepoMock.Verify(r => r.RemovePrescriptionItem(It.Is<PrescriptionItem>(x => x.Id == 11)), Times.Once);
        }

        // the line is not in this prescription
        // OZ-EXAM-13 DeletePrescriptionItem UTC035
        [Fact]
        public async Task DeletePrescriptionItemAsync_ShouldThrow_WhenItemNotFound()
        {
            WithDraft();

            var act = () => _service.DeletePrescriptionItemAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);
        }

        // a finalized prescription
        // OZ-EXAM-13 DeletePrescriptionItem UTC036
        [Fact]
        public async Task DeletePrescriptionItemAsync_ShouldThrow_WhenFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var act = () => _service.DeletePrescriptionItemAsync(DoctorUserId, ExaminationId, 11);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }
    }
}
