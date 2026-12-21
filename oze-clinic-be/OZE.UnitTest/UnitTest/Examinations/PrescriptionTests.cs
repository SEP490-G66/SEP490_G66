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
        // [UTC021] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC022] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC023] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        //   Notes=" Kieng do lanh "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SavePrescriptionNotesAsync_ShouldCreateDraftWithNote()
        {
            var result = await _service.SavePrescriptionNotesAsync(DoctorUserId, ExaminationId, new SavePrescriptionNotesRequest { Notes = " Kieng do lanh " });

            result.Notes.Should().Be("Kieng do lanh");
            _exam.Prescriptions.Should().ContainSingle(x => x.Status == PrescriptionConstants.Draft && x.PrescribedByDoctorId == DoctorId);
        }

        // a note one character over the limit
        // OZ-EXAM-10 SavePrescriptionNotes UTC024
        // [UTC024] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        //   Notes=501 characters
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The prescription note is too long"
        [Fact]
        public async Task SavePrescriptionNotesAsync_ShouldThrow_WhenNoteTooLong()
        {
            var act = () => _service.SavePrescriptionNotesAsync(DoctorUserId, ExaminationId,
                new SavePrescriptionNotesRequest { Notes = new string('a', PrescriptionConstants.NotesMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionNotesTooLong);
        }

        // a finalized prescription must be reopened first
        // OZ-EXAM-10 SavePrescriptionNotes UTC025
        // [UTC025] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is finalized
        // Input: ExaminationId=200
        //   Notes="x"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The prescription is finalized. Reopen it to change it"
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
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=6
        //   Dosage="1 vien"
        //   Frequency="2 lan/ngay"
        //   Duration="3 ngay"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC027] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        //   MedicationName="  "
        //   Quantity=6
        //   Dosage="1 vien"
        //   Frequency="2 lan/ngay"
        //   Duration="3 ngay"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter the medication name"
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenNameMissing()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(name: "  "));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.MedicationNameRequired);
        }

        // quantity 0 is below the minimum
        // OZ-EXAM-11 AddPrescriptionItem UTC028
        // [UTC028] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=0
        //   Dosage="1 vien"
        //   Frequency="2 lan/ngay"
        //   Duration="3 ngay"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The quantity must be a whole number between 1 and the allowed maximum"
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenQuantityZero()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(quantity: 0));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.QuantityInvalid);
        }

        // quantity one over the maximum
        // OZ-EXAM-11 AddPrescriptionItem UTC029
        // [UTC029] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has no prescription
        // Input: ExaminationId=200
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=1001
        //   Dosage="1 vien"
        //   Frequency="2 lan/ngay"
        //   Duration="3 ngay"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The quantity must be a whole number between 1 and the allowed maximum"
        [Fact]
        public async Task AddPrescriptionItemAsync_ShouldThrow_WhenQuantityAboveMaximum()
        {
            var act = () => _service.AddPrescriptionItemAsync(DoctorUserId, ExaminationId, Medication(quantity: PrescriptionConstants.MaxQuantity + 1));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.QuantityInvalid);
        }

        // a finalized prescription
        // OZ-EXAM-11 AddPrescriptionItem UTC030
        // [UTC030] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is finalized
        // Input: ExaminationId=200
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=6
        //   Dosage="1 vien"
        //   Frequency="2 lan/ngay"
        //   Duration="3 ngay"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The prescription is finalized. Reopen it to change it"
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
        // [UTC031] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   ItemId=11
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=20
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC032] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   ItemId=99
        //   MedicationName="Paracetamol 500mg"
        //   Quantity=6
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Medication not found in this prescription"
        [Fact]
        public async Task UpdatePrescriptionItemAsync_ShouldThrow_WhenItemNotFound()
        {
            WithDraft();

            var act = () => _service.UpdatePrescriptionItemAsync(DoctorUserId, ExaminationId, 99, Medication());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);
        }

        // a name one character over the limit
        // OZ-EXAM-12 UpdatePrescriptionItem UTC033
        // [UTC033] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   ItemId=11
        //   MedicationName=301 characters
        //   Quantity=6
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The medication name is too long"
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
        // [UTC034] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   ItemId=11
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC035] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is a draft with medicine item 11
        // Input: ExaminationId=200
        //   ItemId=99
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Medication not found in this prescription"
        [Fact]
        public async Task DeletePrescriptionItemAsync_ShouldThrow_WhenItemNotFound()
        {
            WithDraft();

            var act = () => _service.DeletePrescriptionItemAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);
        }

        // a finalized prescription
        // OZ-EXAM-13 DeletePrescriptionItem UTC036
        // [UTC036] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its prescription is finalized
        // Input: ExaminationId=200
        //   ItemId=11
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The prescription is finalized. Reopen it to change it"
        [Fact]
        public async Task DeletePrescriptionItemAsync_ShouldThrow_WhenFinalized()
        {
            WithDraft(PrescriptionConstants.Finalized);

            var act = () => _service.DeletePrescriptionItemAsync(DoctorUserId, ExaminationId, 11);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }
    }
}
