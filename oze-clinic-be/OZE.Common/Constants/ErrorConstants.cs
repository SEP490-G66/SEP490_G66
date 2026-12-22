using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Common.Constants
{
    public static class ErrorConstants
    {
        public static class AuthMessage
        {
            public const string OtpTooManyRequests = "Too many codes were requested for this phone number or email. Please try again later";
            public const string TooManyRequests = "Too many requests. Please wait a moment and try again";
            public const string OtpAlreadyUsed = "This code has already been used. Continue with the new password";
            public const string InvalidConfirmationLink = "The confirmation link is invalid or has expired";
            public const string EmailNotFound = "Email not found in system";
            public const string EmailCantSent = "Could not send the email. Please try again later.";
            public const string UserExist = "User is exist in system";
            public const string ResetSessionInvalid = "Password reset session is invalid or expired, please request a new code";
            // Register (UC-01). Texts follow the System Messages table of SRS Report 3.
            // MSG07
            public const string FullNameRequired = "Please enter full name.";
            public const string DateOfBirthRequired = "Please enter date of birth.";
            public const string GenderRequired = "Please enter gender.";
            public const string PhoneRequired = "Please enter phone number.";
            public const string EmailRequired = "Please enter email.";
            public const string PasswordRequired = "Please enter password.";
            public const string ConfirmPasswordRequired = "Please enter confirm password.";
            public const string VerificationMethodRequired = "Please enter verification method.";
            public const string SessionIdRequired = "Please enter session id.";
            public const string OtpRequired = "Please enter OTP.";
            // MSG66
            public const string FullNameInvalid = "Full name is invalid. Please check again.";
            public const string DateOfBirthInvalid = "Date of birth is invalid. Please check again.";
            public const string GenderInvalid = "Gender is invalid. Please check again.";
            public const string InvalidPhone = "Phone number is invalid. Please check again.";
            public const string EmailInvalid = "Email is invalid. Please check again.";
            public const string PasswordInvalid = "Password is invalid. Please check again.";
            public const string ConfirmPasswordInvalid = "Confirm password is invalid. Please check again.";
            public const string VerificationMethodInvalid = "Verification method is invalid. Please check again.";
            public const string PasswordResetPhoneOnly = "Password reset is only available via phone number.";
            public const string InvalidOtp = "OTP is invalid. Please check again.";
            public const string InvalidData = "{0} is invalid. Please check again.";
            // MSG10, formatted with the phone number
            public const string PhoneExist = "Patient with phone number {0} already exists in the system.";
            // MSG68
            public const string EmailExist = "Email already exists in the system.";
            // MSG63
            public const string AccountCreated = "Create account success!";
            // TODO(spec): the messages below have no System Message code in the SRS yet.
            public const string OtpSentSms = "OTP has been sent to your phone number.";
            public const string OtpSentEmail = "OTP has been sent to your email.";
            public const string OtpSendFailed = "Could not send the OTP. Please try again later.";
            public const string OtpExpired = "OTP has expired. Please register again.";
            public const string OtpResendTooSoon = "Please wait before requesting another OTP.";
            public const string MultiplePatientRecords = "This phone number belongs to more than one patient record. Please contact the reception desk.";
            public const string UserNotFound = "User not found in system";
            public const string EmailConfirmRequired = "Email confirm Required";
            public const string InvalidLogin = "Invalid login, please check again";
            // Temporary lockout after too many failed attempts (BR-101).
            public const string AccountLocked = "Account is temporarily locked. Please try again later.";
            // Staff/manager disabled the account (MSG80 on FE).
            public const string AccountDisabled = "Account has been disabled. Please contact the clinic.";
            public const string InvalidRefreshToken = "Refresh token is expiry or not found";
            public const string TwoFactorRequired = "Two factor required, please check your code";
            public const string SamePassword = "New password cannot be the same as current password";
            public const string PasswordMismatch = "New password and confirmation password do not match";
            public const string LogoutRequiresToken = "Refresh token or authenticated user is required";
            public const string GoogleTokenInvalid = "Google sign-in token is invalid or expired.";
            public const string GoogleEmailNotVerified = "Google email is not verified.";
            public const string GoogleNotPatient = "Google sign-in is only available for patient accounts.";
            public const string GoogleNotConfigured = "Google sign-in is not configured.";
            public const string GoogleEmailNotConfirmedOnAccount = "This email is on an account but has not been confirmed yet.";
        }

        // Stable codes for login failures (UC-04). FE matches these instead of English message text.
        public static class AuthCode
        {
            public const string InvalidCredentials = "INVALID_CREDENTIALS";
            public const string LockedOut = "LOCKED_OUT";
            public const string AccountDisabled = "ACCOUNT_DISABLED";
            public const string GoogleTokenInvalid = "GOOGLE_TOKEN_INVALID";
            public const string GoogleEmailNotVerified = "GOOGLE_EMAIL_NOT_VERIFIED";
            public const string GoogleNotPatient = "GOOGLE_NOT_PATIENT";
            public const string GoogleNotConfigured = "GOOGLE_NOT_CONFIGURED";
            public const string GoogleEmailNotConfirmedOnAccount = "GOOGLE_EMAIL_NOT_CONFIRMED_ON_ACCOUNT";
        }

        public static class CatalogMessage
        {
            public const string Icd10CodeNotFound = "ICD-10 code not found.";
            public const string Icd10CodeExists = "This ICD-10 code is already in the list.";
            public const string Icd10CodeInvalid = "The ICD-10 code is required and has at most 20 characters.";
            public const string Icd10NameInvalid = "The disease name is required and has at most 300 characters.";
            public const string Icd10GroupInvalid = "The group name has at most 200 characters.";
            public const string Icd10CodeSaved = "ICD-10 code saved.";
            public const string Icd10CodeUnknown = "Choose an ICD-10 code from the clinic's list.";
            public const string ProcedureNotFound = "Procedure not found.";
            public const string ProcedureExists = "A procedure with this name is already in the list.";
            public const string ProcedureNameInvalid = "The procedure name is required and has at most 300 characters.";
            public const string ProcedureUnitInvalid = "Choose a unit from the list.";
            public const string ProcedurePriceInvalid = "Enter the procedure price: a whole number of VND from 0 to 1,000,000,000.";
            public const string ProcedureSaved = "Procedure saved.";
            public const string ProcedureUnknown = "Choose each procedure from the clinic's list.";
        }

        public static class RoomMessage
        {
            public const string HasUpcomingShifts = "This room still has upcoming shifts. Move them to another room before changing its type or taking it out of service.";
            public const string RoomNotFound = "Room not found.";
            public const string RoomNameExist = "A room with this name already exists.";
            public const string InvalidRoomType = "Room type must be GeneralTreatment, MinorSurgery or XRay.";
            public const string InvalidStatus = "Room status must be Active or Inactive.";
            public const string RoomInUse = "This room has schedule or queue history and cannot be deleted. Set its status to Inactive instead.";
            public const string RoomCreated = "Room created successfully.";
            public const string RoomUpdated = "Room updated successfully.";
            public const string RoomDeleted = "Room deleted successfully.";
            public const string InvalidSlotCount = "Slot count must be between 1 and 20.";
            public const string SlotCountBelowOccupancy = "Slot count cannot be lower than the number of patients currently occupying this room.";
            public const string NoFreeSlot = "No free slot is available in this room.";
        }

        // Update profile (UC-08). Texts follow the System Messages table of SRS Report 3.
        public static class ProfileMessage
        {
            public const string NoEmailToConfirm = "There is no email waiting for confirmation";
            public const string ConfirmationEmailSent = "A new confirmation link has been sent to your email";
            // The new email replaces the current one only once the link sent to it is opened
            public const string EmailChangeLinkSent = "Profile saved. A confirmation link has been sent to the new email";
            public const string EmailChangeLinkNotSent = "Profile saved, but the confirmation email could not be sent. Please try again later";
            public const string EmailChanged = "Your email has been confirmed";
            public const string ConfirmationEmailSubject = "OZE Dental - Xác nhận email";
            // {0} the email, {1} the confirmation link
            public const string ConfirmationEmailBody = "<p>Bạn vừa yêu cầu dùng email <b>{0}</b> cho tài khoản OZE Dental.</p><p><a href=\"{1}\">Bấm vào đây để xác nhận</a>. Nếu không phải bạn yêu cầu, hãy bỏ qua email này.</p>";
            public const string ProfileChangedMeanwhile = "Your profile was changed after this code was sent. Please make the change again";
            // MSG64
            public const string ProfileUpdated = "Update profile success!";
            // MSG66
            public const string AddressInvalid = "Address is invalid. Please check again.";
            // MSG39
            public const string PatientNotLinked = "Your account is not linked to a patient record. Please contact the reception desk.";
            // TODO(spec): the messages below have no System Message code in the SRS yet.
            public const string OtpExpired = "OTP has expired. Please update your profile again.";
            public const string UpdateFailed = "Update profile failed";
        }

        // Manage User (UC-44). Texts follow the System Messages table of SRS Report 3.
        // Patient accounts on the manager's account page (api/PatientAccounts)
        public static class PatientAccountMessage
        {
            public const string NotFound = "Patient account not found.";
            public const string AlreadyInactive = "This patient account is already deactivated.";
            public const string AlreadyActive = "This patient account is already active.";
            public const string Deactivated = "Deactivate patient account success!";
            public const string Activated = "Activate patient account success!";
            public const string UpdateFailed = "Update patient account failed";
        }

        public static class StaffMessage
        {
            public const string ImageUrlInvalid = "The photo path cannot exceed 500 characters.";
            public const string IntroductionInvalid = "The introduction cannot exceed 2000 characters.";
            public const string CertificatesInvalid = "The certificates cannot exceed 2000 characters in all.";
            public const string HasUpcomingWork = "This staff member still has shifts or appointments from now on; move or cancel them first";
            public const string LastManager = "The clinic must keep at least one active clinic manager";
            // MSG07
            public const string RoleRequired = "Please enter role.";
            public const string LicenseNumberRequired = "Please enter license number.";
            // MSG66
            public const string RoleInvalid = "Role is invalid. Please check again.";
            public const string SpecializationInvalid = "Specialization is invalid. Please check again.";
            public const string LicenseNumberInvalid = "License number is invalid. Please check again.";
            // MSG67
            public const string StaffNotFound = "Staff not found.";
            // MSG68
            public const string PhoneExist = "Phone number already exists in the system.";
            public const string LicenseNumberExist = "License number already exists in the system.";
            // MSG63
            public const string StaffCreated = "Create staff success!";
            // MSG64
            public const string StaffUpdated = "Update staff success!";
            // MSG70
            public const string AlreadyInactive = "Cannot deactivate because staff is inactive.";
            public const string AlreadyActive = "Cannot activate because staff is active.";
            // TODO(spec): the messages below have no System Message code in the SRS yet.
            public const string CannotChangeOwnRole = "You cannot change your own role.";
            public const string CannotDeactivateSelf = "You cannot deactivate your own account.";
            public const string StaffDeactivated = "Deactivate staff success!";
            public const string StaffActivated = "Activate staff success!";
            public const string UpdateFailed = "Update staff failed";
            public const string CreateFailed = "Create staff failed";
        }
        // Manage Role. Texts follow the System Messages table of SRS Report 3.
        public static class RoleMessage
        {
            // MSG07
            public const string NameRequired = "Please enter role name.";
            // MSG66
            public const string NameInvalid = "Role name is invalid. Please check again.";
            public const string DescriptionInvalid = "Description is invalid. Please check again.";
            // MSG68
            public const string RoleExist = "Role already exists in the system.";
            // MSG67
            public const string RoleNotFound = "Role not found.";
            // MSG63
            public const string RoleCreated = "Create role success!";
            // MSG64
            public const string RoleUpdated = "Update role success!";
            // TODO(spec): the messages below have no System Message code in the SRS yet.
            public const string CreateFailed = "Create role failed";
            public const string UpdateFailed = "Update role failed";
        }

        public static class WorkShiftMessage
        {
            public const string DateRangeTooWide = "The date range cannot be longer than 62 days.";
            public const string StaffNotFound = "Staff not found";
            public const string StaffInactive = "Staff account is inactive";
            public const string RoomNotFound = "Room not found";
            public const string RoomNotActive = "Room is not active";
            public const string InvalidTimeRange = "Shift start time must be earlier than end time";
            public const string ShiftStartOffSlot = "Shift start time must fall on a booking slot boundary";
            public const string PastDate = "Shift date cannot be in the past";
            public const string ShiftOverlap = "This staff member already has a shift that overlaps this time";
            public const string RoomOverlap = "This room is already used by another shift at that time";
            public const string ReceptionOverlap = "The reception desk already has a receptionist on this shift";
            public const string WorkShiftNotFound = "Work shift not found";
            public const string InvalidDateRange = "From date must be earlier than or equal to to date";
            public const string ShiftAlreadyStarted = "Cannot delete a work shift that has already started or passed";
            public const string ShiftHasAppointments = "Cannot delete this work shift because it has booked appointments. Please move the appointments first";
            public const string CannotUpdateStartedShift = "Cannot update a work shift that has already started or passed";
            public const string ShiftHasAppointmentsCannotChange = "Cannot change staff, date or time of this work shift because it has booked appointments. Please move the appointments first";
            public const string BulkShiftInvalidRange = "Bulk shift date range is invalid or longer than 62 days";
            public const string BulkShiftInvalidSlots = "Bulk shift slots are invalid or overlap each other";
            public const string BulkShiftInvalidStaff = "Bulk shift must include between 1 and 20 unique staff members";
            public const string BulkShiftInvalidDaysOfWeek = "Bulk shift days of week must be between 0 (Sunday) and 6 (Saturday) and not empty";
            public const string BulkShiftNothingToCreate = "No valid work shifts to create";
            public const string BulkShiftBatchOverlap = "This shift overlaps another shift in the same bulk request";
        }
        public static class Common
        {
            public const string NotFound = "Not Found";
            // MSG02
            public const string NoData = "No Data.";
        }

        public static class ServiceMessage
        {
            public const string WebsiteSlugRequired = "Please enter the web address (slug) of a service shown on the website.";
            public const string WebsiteSlugInvalid = "The web address may only contain lowercase letters a-z, digits and dashes.";
            public const string WebsiteSlugExist = "Another service already uses this web address.";
            public const string WebsiteContentInvalid = "Each benefit and step needs a title.";
            public const string SessionTemplateTooManySessions = "A treatment template can have at most 20 sessions.";
            public const string SessionTemplateContentInvalid = "Each session of the template needs a content of at most 200 characters.";
            public const string SessionTemplatePercentInvalid = "The sessions' percentages must be whole numbers from 0 to 100 that add up to 100%.";
            public const string SessionTemplateAmountInvalid = "The sessions' amounts must be whole đồng from 0 that add up to the price.";
            public const string SessionTemplateNotForImaging = "An X-ray service has no treatment sessions.";
            public const string SessionTemplateByVariant = "This service has several variants: set the treatment template on each variant.";
            public const string HasVariantsInUse = "A variant of the service is still in an appointment not done yet, so \"several variants\" cannot be turned off.";
            public const string VariantsNotEnabled = "Turn on \"several variants\" for the service before adding variants.";
            public const string SessionTemplateSaved = "Treatment template saved.";
            public const string HasOpenAppointments = "This service is in appointments that are not finished yet; it cannot be turned off now";
            public const string ImagingModalityInvalid = "Imaging modality must be one of: PANORAMIC, PERIAPICAL, CEPHALOMETRIC, CBCT";
            public const string ImagingAreaModeInvalid = "Imaging area mode must be one of: TEETH, SIDES, FIXED";
            public const string ImagingDefaultAreaRequired = "Please enter the area of the imaging service.";
            public const string ImagingAreaOptionsRequired = "Please enter at least one area choice.";
            public const string ImagingJawsInvalid = "The jaws of a dental chart must be UPPER and/or LOWER.";
            public const string ServiceNotFound = "Service not found in system";
            public const string ServiceCodeExist = "Service code already exists in system";
            public const string ServiceNameExist = "Service name already exists in system";
            public const string ServiceInUse = "Cannot delete service because it is currently linked to existing invoices or treatment plan stages. Please deactivate the service instead.";
            public const string InvalidRoomType = "Required room type must be one of: GeneralTreatment, MinorSurgery, XRay";
            public const string InvalidPrice = "Reference price must be greater than or equal to 0";
            public const string InvalidEstimatedMinutes = "Estimated minutes must be greater than 0";
        }

        // System configuration (clinic manager)
        public static class SystemConfigMessage
        {
            public const string NotFound = "Configuration not found.";
            public const string ValueRequired = "Please enter a value.";
            public const string ValueTooLong = "Value cannot exceed 500 characters.";
            public const string InvalidInt = "Value must be a whole number greater than or equal to 0.";
            public const string MustBePositive = "Value must be greater than 0.";
            public const string InvalidBool = "Value must be true or false.";
            public const string InvalidDecimal = "Value must be a number.";
            public const string InvalidJson = "Value must be valid JSON.";
            public const string InvalidTime = "Value must be a time in HH:mm format.";
            public const string WorkTimeOrder = "Opening time must be earlier than closing time.";
            public const string BreakTimeOrder = "The break must start before it ends, inside working hours.";
            public const string ServiceCodeNotFound = "No active service has this code.";
            public const string InvalidPhone = "Value must be a phone number of 8 to 15 digits.";
            public const string OutOfRange = "Value is outside the allowed range.";
        }

        // Fake clinic time (clinic manager, test servers only)
        public static class ClinicClockMessage
        {
            public const string NotAllowed = "The clinic time can only be changed on a test server.";
            public const string TimeRequired = "Please choose a date and time.";
            public const string InvalidTime = "The date and time are not valid; use yyyy-MM-dd HH:mm.";
            public const string InvalidMode = "The mode must be Frozen or Running.";
        }

        // Audit log, read only (clinic manager)
        public static class AuditLogMessage
        {
            public const string NotFound = "Audit log not found.";
            public const string InvalidDateRange = "From date must be on or before to date.";
        }

        // In-app notifications (F-CRM-03)
        public static class NotificationMessage
        {
            public const string NotFound = "Notification not found.";
        }

        // Service variant management for the clinic manager
        public static class ServiceVariantMessage
        {
            public const string VariantNotFound = "Service variant not found in system";
            public const string VariantCodeExist = "Variant code already exists in system";
            public const string InvalidPrice = "Reference price must be greater than or equal to 0";
            public const string InvalidEstimatedMinutes = "Estimated minutes must be greater than 0";
            public const string InvalidDisplayOrder = "Display order must be greater than or equal to 0";
            public const string HasOpenAppointments = "This variant is in appointments that are not finished yet; it cannot be turned off now";
            public const string VariantInUse = "Cannot delete variant because it is already used in appointments. Please deactivate the variant instead.";
        }

        // Track Treatment Progress (UC-52 / SCRUM-351). Texts follow System Messages where applicable.
        public static class TreatmentPlanMessage
        {
            public const string AssignedDoctorInvalid = "The doctor chosen for a session is not an active doctor";
            public const string SessionsOverPrice = "The sessions of a service cost more than the service price";
            public const string SessionsUnderPrice = "The sessions of a service cost less than the service price";
            public const string NoAccess = "You do not have access to this patient's treatment plan";
            // MSG67
            public const string PlanNotFound = "Treatment plan not found.";
            public const string StageNotFound = "Treatment stage not found.";
            // MSG70
            public const string PlanNotApproved = "Cannot start treatment because the plan is not approved.";
            public const string EarlierStageNotCompleted = "Cannot start this stage because an earlier stage is not completed.";
            public const string StageNotScheduled = "Cannot start this stage because it is not scheduled.";
            public const string SessionTodayNeedsExamination = "A session is done today only during an examination of this patient that you are doing.";
            public const string SessionNotNext = "Only the next session of this service can be done today.";
            public const string StageNotInProgress = "Cannot update or complete this stage because it is not in progress.";
            public const string PlanNotInProgress = "Cannot complete this stage because the plan is not in progress.";
            // MSG07 / BR-187
            public const string NotesRequiredWhenCostDiffers = "Please enter a note when the actual cost differs from the estimated cost.";
            // MSG66
            public const string InvalidActualCost = "Actual cost is invalid. Please check again.";
            public const string InvalidProcedure = "Each procedure needs a name of at most 300 characters, a unit from the list, and a quantity from 1 to 1000.";
            public const string ProcedurePriceRequired = "Enter the price of each procedure that is not in the clinic's list (0 if free).";
            public const string ProcedurePriceNoteRequired = "Give the reason when a procedure's price differs from the clinic's list (at most 500 characters).";
            public const string ProcedureServiceUnknown = "Pick a service in use, and one of its types when it has some.";
            public const string StageResultTooLong = "The treatment result is at most 2000 characters.";
            public const string ScheduledDateInvalid = "Scheduled date is invalid. Please check again.";
            // MSG67
            public const string NextStageNotFound = "Next treatment stage not found.";
            public const string OpenPlanExists = "This examination already has an open treatment plan.";
            public const string StagesRequired = "Please add at least one treatment stage.";
            public const string VariantNotOfService = "The service type does not belong to this service or is no longer offered.";
            public const string QuantityInvalid = "Quantity must be a whole number from 1 to 99.";
            public const string PlanNotEditable = "Only a draft or proposed treatment plan can be edited. A plan the patient agreed to is changed with a new version.";
            public const string PlanEditOnlyInExamination = "A plan the patient agreed to can only be changed while you are examining the patient.";
            public const string LockedStageChanged = "A session already done, in progress, booked or invoiced cannot be removed.";
            public const string UnpaidRestRemoved = "A service already started or invoiced still has money to collect: its last session cannot be removed.";
            public const string OnlyDraftCanBeDeleted = "Only a draft treatment plan can be deleted.";
            public const string PlanInvoiced = "This treatment plan already has an invoice, so it can no longer be changed.";
            public const string DuplicateStage = "A treatment stage is listed more than once.";
            public const string OnlyDraftCanBeProposed = "Only a draft treatment plan can be proposed to the patient.";
            public const string OnlyProposedCanBeApproved = "Only a proposed treatment plan can be approved.";
            public const string NoStageAccepted = "Bệnh nhân chưa đồng ý dịch vụ nào. Nếu bệnh nhân từ chối cả kế hoạch, hãy chọn Từ chối.";
            public const string AcceptedStageNotInPlan = "Có dịch vụ được chọn không thuộc kế hoạch này.";
            public const string PlanNotCancellable = "This treatment plan is already completed or cancelled. A draft plan is deleted instead.";
            public const string StageStillInProgress = "A treatment stage is still in progress. Please complete it before cancelling the plan.";
            public const string CancelReasonRequired = "Please enter the reason for cancelling the treatment plan.";
            public const string ExaminationIdRequired = "Examination id is required to create a treatment plan.";
            public const string CannotCreateNewVersion = "Only an approved or in-progress treatment plan can be changed with a new version.";
            public const string StageNotMovable = "A session already done or cancelled stays in the old version and cannot be changed.";
            public const string PlanNotRejectable = "Only a treatment plan the patient has not agreed to yet can be rejected.";
            public const string RejectReasonRequired = "Please enter the reason the patient did not agree to the treatment plan.";
            public const string StageAlreadyCompleted = "This treatment stage is already completed.";
            public const string StageNotCancellable = "Only a session not started yet can be cancelled.";
            public const string PlanOutcomeRequired = "This is the last session left: choose whether the plan is completed or stopped.";
            public const string FollowUpAppointmentOrPlanRequired = "Either a previous appointment ID or a treatment plan ID is required.";
        }
        public static class AppointmentChangeRequestMessage
        {
            public const string PatientNotFound = "Patient profile not found.";
            public const string TargetRequired = "Please choose the visit to change.";
            public const string VisitNotFound = "Visit not found.";
            public const string BookedByPatient = "You booked this appointment yourself, change or cancel it directly.";
            public const string VisitNotOpen = "This visit can no longer be changed.";
            public const string TypeInvalid = "Please choose reschedule or cancel.";
            public const string ReasonRequired = "Please give a reason.";
            public const string ReasonInvalid = "Reason must be at most 200 characters.";
            public const string NoteInvalid = "Note must be at most 500 characters.";
            public const string PreferredTimesInvalid = "You can give at most 3 preferred times, 50 characters each.";
            public const string AlreadyRequested = "You already sent a request for this visit, the front desk will call you.";
            public const string RequestNotFound = "Request not found.";
            public const string NotPending = "This request has already been handled.";
            public const string OutcomeInvalid = "Please choose what was done: rescheduled, cancelled or kept.";
            public const string Created = "Request sent. The front desk will call you.";
            public const string Withdrawn = "Request withdrawn.";
            public const string Resolved = "Request handled.";
            public const string NotWaitingDoctor = "This request is not waiting for the doctor.";
            public const string NotReviewDoctor = "This request was sent to another doctor.";
            public const string DecisionInvalid = "Please choose: keep the session, cancel the session or stop the plan.";
            public const string DoctorNoteRequired = "Please enter the result of your review.";
            public const string Decided = "Decision saved.";
        }

        public static class AppointmentMessage
        {
            public const string ArrangedByClinic = "This visit was arranged by the clinic. Please send a change request instead.";
            public const string RecordChangedMeanwhile = "This record was changed by someone else. Please reload and try again";
            public const string ServiceNotFound = "Service not found";
            public const string ServiceInactive = "This service is not available for booking";
            public const string PatientProfileNotFound = "No patient profile is linked to this account";
            public const string VariantNotFound = "Service variant not found";
            public const string VariantInactive = "This service variant is not available for booking";
            public const string VariantRequired = "Please choose a variant for the service {0}";
            public const string OneVariantPerService = "Please choose only one variant for the service {0}";
            public const string GeneralExamServiceMissing = "The general exam service is not set up. Please contact the clinic";
            public const string ServicesNeedDifferentRooms = "These services need different rooms and cannot be booked in one appointment";
            public const string DateRequired = "Appointment date is required";
            public const string SlotRequired = "Appointment time slot is required";
            public const string PastDate = "Appointment date cannot be in the past";
            public const string TooFarAhead = "Appointment date is too far in advance";
            public const string DateRangeInvalid = "From date must be on or before To date.";
            public const string DateRangeTooLong = "The date range must be at most 62 days.";
            public const string SlotNotAvailable = "This time slot is no longer available. Please choose another time";
            public const string IdempotencyKeyInvalid = "The Idempotency-Key header must be 8 to 64 letters, digits, '-' or '_'";
            // The key of an earlier booking sent again by another account
            public const string IdempotencyKeyReused = "This Idempotency-Key was already used for another booking";
            // Two copies of the same booking request arrived together; the first one saves it
            public const string DuplicateBookingRequest = "This booking request was already received";
            public const string DependentLinkInvalid = "A family member can only be linked to a record without an account";
            public const string VisitReasonRequired = "Please enter the reason for the visit";
            public const string WalkInPatientInClinic = "The patient is already being seen today";
            public const string WalkInPatientHasConfirmedToday = "The patient has a confirmed appointment today. Check in that appointment instead";
            public const string WalkInGuestHasBookingToday = "This phone number already has a booking made without an account today. Check in that booking instead";
            public const string PatientNotProvisional = "This appointment already belongs to a patient record and cannot be linked to another";
            public const string PatientHasUnfinishedAppointment = "You already have an appointment that is not finished. Please finish or cancel it before booking a new one";
            // The patient has an approved or running treatment plan: only its sessions (and follow-ups) can be booked until it is cancelled
            public const string PatientHasActiveTreatmentPlan = "This patient is undergoing a treatment plan. Book the next session of the plan, or cancel the plan before booking a new appointment";
            public const string TreatmentStageNeedsPatient = "Choose the patient record before booking a treatment plan session";
            public const string TreatmentStageNotFound = "This treatment plan session was not found for the patient";
            public const string TreatmentStageNotOpen = "This treatment plan session is already done or cancelled, or its plan is not being carried out";
            public const string TreatmentStageAlreadyBooked = "This treatment plan session already has an appointment";
            public const string MinorSurgeryNeedsPlanSession = "Minor surgery is booked only for a treatment plan session set by a doctor";
            public const string TreatmentStageDoctorMismatch = "A treatment plan session is booked with the doctor chosen for it in the plan";
            public const string PhoneNotVerified = "Please verify your phone number before booking an appointment";
            public const string ConfigMissing = "System configuration {0} is missing";
            public const string AppointmentNotFound = "Appointment not found in system";
            public const string OnlyOpenCanBeCancelled = "Only an appointment that is pending or confirmed can be cancelled";
            public const string CancelDeadlinePassed = "It is too close to the appointment time to cancel online. Please call the clinic";
            public const string OnlyOpenCanBeRescheduled = "Only an appointment that is pending or confirmed can be rescheduled";
            public const string ConfirmedChangedByClinicOnly = "This appointment has been confirmed. Please call the clinic to reschedule or cancel it";
            public const string RescheduleDeadlinePassed = "It is too close to the appointment time to reschedule online. Please call the clinic";
            public const string ReasonRequired = "Cancellation reason is required";
            public const string OnlyConfirmedCanBeCheckedIn = "Only a confirmed appointment can be checked in";
            public const string CheckInNeedsConfirmation = "This appointment is not confirmed yet. Please confirm it before check-in";
            public const string CheckInWrongDay = "Check-in is only possible on the day of the appointment";
            public const string PatientTimeOverlap = "The patient already has an appointment at this time";
            public const string CheckInDoctorShiftEnded = "The doctor has already ended the shift today";
            public const string DoctorNotOnShiftCannotStart = "You are not on a shift now. Start your shift to see new patients; only patients you have already examined can still be seen";
            public const string NoShowOnlyWaiting = "Only a patient who is checked in and waiting can be marked as not there";
            public const string NoShowAlreadyExamined = "The doctor has already started on this patient; the doctor completes the examination instead";
            public const string ReassignOnlyWaiting = "Only a patient who is checked in and waiting can be moved to another doctor";
            public const string ReassignAlreadyExamined = "This patient was already seen by the doctor and stays with that doctor";
            public const string ReassignWrongDay = "A patient can only be moved to another doctor on the day of the appointment";
            public const string ReassignSameDoctor = "The patient is already with this doctor";
            public const string ReassignReasonRequired = "Please enter why the patient is moved to another doctor";
            // A doctor refers the patient being examined to the minor surgery room
            public const string ReferOnlyInExamination = "Only the patient you are examining can be referred to another room";
            public const string ReferWhileImaging = "The patient is waiting for an X-ray. Refer the patient after the film is done";
            public const string ReferSameDoctor = "You work in the minor surgery room today; continue the examination there instead";
            public const string ReferNoSurgeryShift = "No doctor works in the minor surgery room today";
            public const string DoctorNoSuitableShiftToday = "The doctor has no shift today in a room that suits these services";
            public const string DoctorProfileNotFound = "No doctor profile is linked to this account";
            public const string PriorityInvalid = "Priority must be 0 (normal), 1 (high) or 2 (urgent)";
            public const string PriorityReasonRequired = "A reason is required when the priority is above normal";
            public const string PriorityOnlyForWaiting = "The priority can only be changed while the patient is checked in and waiting";
            public const string OnlyPendingCanBeConfirmed = "Only an appointment that is waiting for confirmation can be confirmed";
            public const string ConfirmTooLate = "An appointment must be confirmed at least {0} hour(s) before its time";
            public const string OnlyCheckedInCanStartExamination = "Only a patient who is checked in can be examined";
            public const string ExaminationWrongDay = "An examination can only be started on the day of the appointment";
            public const string DoctorAlreadyExamining = "You are already examining another patient. Complete that examination first";
            public const string OnlyInServiceCanBeCompleted = "Only an examination that is in progress can be completed";
            public const string ExaminationNotFound = "No examination was found for this appointment";
            public const string ExaminationAlreadyLocked = "This examination is already completed and locked";
            public const string OnlyCheckedInCanBeStarted = "Only a checked-in appointment can be started";
            public const string NotAssignedDoctor = "You can only examine your own appointments";
            public const string ExtendOnlyInService = "Only a visit being examined today can be extended";
            public const string ExamFeeOnlyPlanSession = "The exam fee can be chosen only for a visit booked for a treatment plan session";
            public const string ExamFeeOnlyInService = "The exam fee can be chosen only while the visit is being examined";
            public const string ExamFeeUpdated = "Exam fee updated";
            public const string ExtendNeedsBookedTime = "Only a visit with a booked time can be extended";
            public const string ExtendMinutesInvalid = "Extra minutes must be between 1 and 240";
            public const string ExtendReasonRequired = "A reason is required to extend the visit";
            public const string ExtendNotNeeded = "The visit still ends in time; no extension is needed";
            public const string ExtendNotAvailable = "The visit cannot be extended: the added time is outside the shift or already taken";
            public const string ExaminationAlreadyStarted = "This appointment already has an examination";
            public const string FollowUpAlreadyScheduled = "A follow-up appointment has already been scheduled for this visit";
            public const string ExaminationNotFoundForAppointment = "No examination was found for this appointment";
        }
        public static class PatientMessage
        {
            public const string DateOfBirthTooEarly = "Date of birth cannot be before 01/01/1900";
            public const string InvalidEmergencyPhone = "Emergency contact phone number is invalid";
            public const string MedicalProfileDateRange = "The start date must not be after the end date";
            public const string HasOpenAppointments = "This patient has appointments that are not finished yet; cancel or complete them first";
            public const string PatientNotFound = "Patient not found in system";
            public const string PhoneExist = "Phone number already exists in system";
            public const string EmailExist = "Email already belongs to another patient record";
            public const string InvalidGender = "Gender must be Male or Female";
            public const string InvalidBloodType = "Blood type must be one of: A+, A-, B+, B-, AB+, AB-, O+, O-";
            public const string InvalidRecordType = "Record type must be one of: History, Condition, Allergy, Medication";
            public const string InvalidSeverity = "Severity must be one of: Mild, Moderate, Severe";
            public const string InvalidStatus = "Status must be one of: Active, Resolved, Discontinued";
            public const string InvalidDateOfBirth = "Date of birth cannot be in the future";
            public const string TooYoungToBook = "The patient must be at least 3 years old to book an appointment";
            public const string DateOfBirthMissing = "The patient record has no date of birth. Please add it before booking";
            public const string ContactManagedByAccount = "This patient has an account; only the patient can change the phone number or email in the app";
        }
        // Family members a patient account books for (shown as is on the "Người thân" page)
        public static class DependentMessage
        {
            public const string NotFound = "Không tìm thấy hồ sơ người thân.";
            public const string FullNameRequired = "Vui lòng nhập họ và tên.";
            public const string FullNameTooLong = "Họ và tên tối đa 100 ký tự.";
            public const string DateOfBirthRequired = "Vui lòng nhập ngày sinh.";
            public const string DateOfBirthInFuture = "Ngày sinh không được sau ngày hôm nay.";
            public const string TooYoungToBook = "Người thân phải từ đủ 3 tuổi trở lên mới đặt lịch được.";
            public const string GenderRequired = "Vui lòng chọn giới tính.";
            public const string RelationshipInvalid = "Vui lòng chọn quan hệ với người thân.";
            public const string TooMany = "Mỗi tài khoản chỉ thêm được tối đa 10 người thân.";
            public const string HasOpenAppointment = "Người thân còn lịch hẹn chưa hoàn tất nên chưa xoá được.";
            public const string Created = "Đã thêm người thân.";
            public const string Updated = "Đã cập nhật thông tin người thân.";
            public const string Deleted = "Đã xoá hồ sơ người thân.";
        }
        public static class DoctorScheduleMessage
        {
            public const string DoctorNotFound = "Doctor profile not found";
            public const string ShiftNotFound = "Work shift not found";
            public const string InvalidDateRange = "From date must be earlier than or equal to to date";
            public const string DateRangeTooLong = "You can view at most one week at a time";
            public const string ShiftNotToday = "Only a shift of today can be started or ended";
            public const string ShiftAlreadyStarted = "This shift has already been started";
            public const string ShiftTooEarlyToStart = "It is too early to start this shift";
            public const string ShiftOverCannotStart = "The time of this shift is over, it cannot be started";
            public const string ShiftNotStarted = "Start the shift before ending it";
            public const string ShiftAlreadyEnded = "This shift has already been ended";
            public const string ExaminationStillRunning = "Finish the examination in progress before ending the shift";
            public const string ShiftNotEnded = "This shift has not been ended";
            public const string ShiftTimeOver = "The time of this shift is over, it cannot be reopened";
            public const string RoomInUse = "The room is already used by another doctor's shift";
            public const string ShiftEndedNoticeSubject = "OZE Dental - Your appointment needs to change";
            public const string ShiftReopenedReason ="The shift was reopened after it had been ended by mistake";
            public const string NoShowReason ="The doctor ended the shift before the patient was examined";
        }
        public static class MedicalRecordMessage
        {
            public const string DoctorNotFound = "Doctor profile not found";
            public const string PatientNotFound = "Patient not found";
            public const string ExaminationNotFound = "Examination not found";
            public const string AccessDenied = "You do not have permission to view this patient's medical record";
        }

        // Writing the content of an examination: services, notes and diagnoses
        public static class ExaminationMessage
        {
            // Addenda (F-EXM-08)
            public const string AddendumOnlyLocked = "Addenda can only be added to a locked examination. Edit the examination directly";
            public const string AddendumTypeInvalid = "The addendum type must be one of: Correction, Addition, Clarification";
            public const string AddendumContentRequired = "Please enter the addendum content";
            public const string AddendumContentTooLong = "Addendum content cannot exceed 2000 characters";
            public const string AddendumOriginalRequired = "Please enter the original content being corrected";
            public const string AddendumOriginalTooLong = "Original content cannot exceed 2000 characters";
            public const string NothingRecorded = "Please record at least a diagnosis or clinical notes before completing the examination";
            public const string SymptomsRequiredToFinish = "Please record the symptoms before completing the examination";
            public const string SymptomsRequiredForDiagnosis = "Please record the symptoms before adding a diagnosis";
            public const string ToothFindingRequiredForDiagnosis = "Please record the condition of the teeth before adding a diagnosis";
            public const string DiagnosisTeethRequired = "Please choose the teeth this diagnosis is about";
            public const string DiagnosisToothNotRecorded = "Each tooth of a diagnosis must have a recorded condition in this examination";
            public const string ToothFindingUsedByDiagnosis = "This tooth is part of a diagnosis: change or remove the diagnosis first";
            public const string PrescriptionNotFinalized = "Please finalize the prescription, or delete it, before completing the examination";
            public const string PlanNotDecided = "The treatment plan of this examination is still a draft. Save the treatment plan or take every service out of it before completing the examination";
            public const string NotExaminingDoctor = "You can only work on the examinations you are performing";
            public const string AlreadyLocked = "This examination is already completed and locked, it can no longer be edited";
            public const string ChiefComplaintTooLong = "The reason for the visit is too long";
            public const string ClinicalNotesTooLong = "The clinical notes are too long";
            public const string DiagnosisNameRequired = "Please enter the diagnosis name";
            public const string DiagnosisNameTooLong = "The diagnosis name is too long";
            public const string DiagnosisCodeTooLong = "The diagnosis code is too long";
            public const string DiagnosisDescriptionTooLong = "The diagnosis description is too long";
            public const string DiagnosisNotFound = "Diagnosis not found in this examination";
            public const string ServiceAlreadyAdded = "This service is already in the appointment";
            public const string ServiceItemNotFound = "Service not found in this appointment";
            public const string CannotRemoveLastService = "An appointment must keep at least one service";
            public const string VariantMismatch = "This variant does not belong to the selected service";
            public const string ToothNumberInvalid = "The tooth number is not valid. Use the FDI number, for example 46";
            public const string ToothNotesTooLong = "The tooth notes are too long";
            public const string ToothFindingNotFound = "Tooth finding not found";
            public const string ToothFindingConditionRequired = "Please enter the tooth condition";
            public const string ToothFindingConditionTooLong = "The tooth condition is too long";
            public const string ToothFindingSurfaceInvalid = "Tooth surfaces must be M, O, D, B or L";
            public const string SymptomsInvalid = "Too many symptoms, or a symptom is too long";
            public const string DiagnosisTeethInvalid = "Too many teeth for one diagnosis";
            public const string MedicationNameRequired = "Please enter the medication name";
            public const string MedicationNameTooLong = "The medication name is too long";
            public const string DosageTooLong = "The dosage is too long";
            public const string FrequencyTooLong = "The frequency is too long";
            public const string DurationTooLong = "The duration is too long";
            public const string InstructionsTooLong = "The instructions are too long";
            public const string PrescriptionNotesTooLong = "The prescription note is too long";
            public const string QuantityInvalid = "The quantity must be a whole number between 1 and the allowed maximum";
            public const string PrescriptionItemNotFound = "Medication not found in this prescription";
            public const string PrescriptionFinalized = "The prescription is finalized. Reopen it to change it";
            public const string PrescriptionNothingToFinalize = "Add at least one medication before finalizing the prescription";
            public const string FollowUpDateMustBeFuture = "Follow-up date must be in the future";
            public const string FollowUpDateFull = "The doctor has no free time left on the follow-up date. Please pick another day";
            public const string FollowUpNotesTooLong = "Follow-up notes are too long";
            public const string FollowUpAppointmentAlreadyScheduled = "A follow-up appointment has already been scheduled for this examination";
            public const string FollowUpNotSet = "No follow-up date has been set for this examination";
            public const string ExaminationNotFound = "Examination not found";
        }

        // Request Imaging (UC-82). Texts follow the System Messages table of SRS Report 3.
        public static class QueueMessage
        {
            public const string EntryNotFound = "Queue number not found";
            public const string OnlyCalledCanBeSkipped = "Only a number that has been called can be skipped";
            public const string DoctorNotOnShift = "You are not on a shift now. Start your shift to call new patients; only patients you have already examined can still be called";
            public const string OnlyWaitingCanBeCalled = "Only a number that is waiting can be called";
            public const string NotInTodayQueue = "This number is not in today's queue";
            public const string NotYourPatientToCall = "You can only call your own patients";
            public const string NotYourPatient = "You can only skip your own patients";
            public const string DoctorAlreadyHasPatient = "You already have a patient. Mark that patient absent or finish the visit before calling another one";
            public const string PatientAtImaging = "This patient is at imaging. The patient comes back to your queue when the result is sent";
            public const string NotInImagingQueue = "This patient is not waiting in the imaging queue";
            public const string OnlyCalledCanAttend = "Only a patient who has been called can be marked present";
            public const string NotYourPatientToMark = "You can only mark your own patients";
            public const string AttendBeforeStart = "Mark the patient present before starting";
            public const string TechnicianNotFound = "Imaging technician profile not found";
            public const string PriorityOnlyReceptionist = "Only the receptionist can change the priority of a patient in the queue";
            public const string PriorityOnlyWaiting = "The priority can only be changed while the patient is waiting in the queue";
            public const string PriorityChangeReasonRequired = "Please enter why the priority is changed";
            public const string PriorityReasonTooLong = "The reason can be at most 500 characters";
            // {0}: the numbers waiting ahead, {1}: the number chosen
            public const string CalledOutOfOrder = "Waiting ahead of number {1}: {0}. Call number {1} anyway?";
            public const string TechnicianAlreadyHasPatient = "You already have a patient in the imaging room. Mark that patient absent or send the result before calling another one";
        }

        // The minor surgery room: call, present, start, procedures, finish (after the examination, same visit)
        public static class MinorSurgeryMessage
        {
            public const string NotMinorSurgery = "This number is not in the minor surgery queue";
            public const string NotYourPatient = "You can only serve your own patients of the minor surgery room";
            public const string NotInProgress = "Start the minor surgery before recording its procedures or finishing it";
            public const string NoProcedures = "Record at least one procedure before finishing the minor surgery";
            public const string InvalidProcedure = "Each procedure needs a name of at most 300 characters, content of at most 500 characters and a price of at least 0";
            public const string VisitNotInService = "This visit is no longer in progress";
        }

        public static class ImagingRequestMessage
        {
            // MSG07
            public const string ImagingTypeRequired = "Please enter imaging type.";
            public const string ServiceRequired = "Please choose an imaging service.";
            public const string ServiceInvalid = "The imaging service is not available. Please choose another one.";
            public const string ChargeAlreadyPaid = "Money was already taken for this imaging order. Cancel it after the money is refunded.";
            public const string TargetAreaRequired = "Please enter target area.";
            public const string ClinicalIndicationRequired = "Please enter clinical indication.";
            // MSG66
            public const string ImagingTypeInvalid = "Imaging type is invalid. Please check again.";
            public const string TargetAreaInvalid = "Target area is invalid. Please check again.";
            public const string ClinicalIndicationInvalid = "Clinical indication is invalid. Please check again.";
            // MSG70
            public const string ExaminationNotInProgress = "Cannot request imaging because the examination is {0}.";
            // MSG71
            public const string RequestSubmitted = "Imaging request has been submitted.";
            public const string NotExaminingDoctor = "You do not have permission to request imaging for this examination.";
            public const string CannotViewRequests = "You do not have permission to view imaging requests for this examination.";
            // MSG67
            public const string RequestNotFound = "Imaging request not found.";
            public const string CannotViewRequest = "You do not have permission to view this imaging request.";
            public const string CancelReasonRequired = "Please enter cancel reason.";
            public const string CancelReasonInvalid = "Cancel reason is invalid. Please check again.";
            public const string CannotCancelRequest = "You do not have permission to cancel this imaging request.";
            public const string RequestNotPending = "Cannot cancel imaging request because the imaging request is {0}.";
            public const string RequestNotOpen = "Cannot complete imaging request because the imaging request is {0}.";
            public const string RequestCancelled = "Cancel imaging request success!";
            public const string WebhookSignatureMissing = "Missing webhook signature";
            public const string WebhookSignatureInvalid = "Invalid webhook signature";
            public const string WebhookSecretNotConfigured = "Webhook secret is not configured";
            public const string WebhookPayloadInvalid = "Invalid payload";
            // MSG02
            public const string QueueEmpty = "No Data.";
        }

        // Documents the doctor asks the patient to submit ("Yêu cầu bổ sung tài liệu")
        public static class DocumentRequestMessage
        {
            public const string DocumentNameRequired = "Please enter document name.";
            public const string DocumentNameInvalid = "Document name must be at most 200 characters.";
            public const string NoteInvalid = "Note must be at most 500 characters.";
            public const string ExaminationNotInProgress = "Cannot request documents because the examination is {0}.";
            public const string NotExaminingDoctor = "You do not have permission to request documents for this examination.";
            public const string CannotViewRequests = "You do not have permission to view document requests for this examination.";
            public const string RequestNotFound = "Document request not found.";
            public const string CannotCancelRequest = "You do not have permission to cancel this document request.";
            public const string RequestNotPending = "Cannot cancel document request because the document request is {0}.";
            public const string PatientNotFound = "Patient profile not found.";
            public const string CannotSubmit = "You do not have permission to submit documents for this request.";
            public const string RequestCancelledCannotSubmit = "Cannot submit documents because the document request is Cancelled.";
            public const string UploadFilesRequired = "Please choose at least one file.";
            public const string UploadTooManyFiles = "You can upload at most 10 files at a time.";
            public const string UploadFileTypeInvalid = "{0} is not a supported file. Use .pdf, .jpg, .jpeg or .png.";
            public const string UploadFileTooLarge = "{0} is larger than 20 MB.";
            public const string UploadFileEmpty = "{0} is empty.";
            public const string DocumentNotFound = "Document not found.";
            public const string CannotViewDocument = "You do not have permission to view this document.";
            public const string RequestCreated = "Document request has been sent to the patient.";
            public const string RequestCancelled = "Document request has been cancelled.";
            public const string FilesUploaded = "Documents uploaded.";
        }

        // Documents the patient uploads without a doctor's request ("Cung cấp tài liệu")
        public static class ProvidedDocumentMessage
        {
            public const string DocumentNameRequired = "Please enter document name.";
            public const string DocumentNameInvalid = "Document name must be at most 200 characters.";
            public const string CategoryInvalid = "Please choose the document type.";
            public const string PerformedOnRequired = "Please choose the date it was done.";
            public const string ProviderAddressRequired = "Please enter where it was done.";
            public const string NoteInvalid = "Note must be at most 500 characters.";
            public const string CannotDeleteSeen = "A doctor has already seen this document, it can no longer be deleted.";
            public const string ProviderAddressInvalid = "Provider address must be at most 300 characters.";
            public const string PerformedOnInFuture = "Performed date cannot be in the future.";
            public const string UploadFilesRequired = "Please choose at least one file.";
            public const string UploadTooManyFiles = "You can upload at most 5 files for a document.";
            public const string UploadFileTypeInvalid = "{0} is not a supported file. Use .pdf, .jpg, .jpeg or .png.";
            public const string UploadFileTooLarge = "{0} is larger than 20 MB.";
            public const string UploadFileEmpty = "{0} is empty.";
            public const string DocumentNotFound = "Document not found.";
            public const string CannotDelete = "You do not have permission to delete this document.";
            public const string Uploaded = "Document uploaded.";
            public const string Deleted = "Document deleted.";
        }

        // Capturing on the X-ray simulator and reading the stored pictures
        public static class ImagingCaptureMessage
        {
            public const string TechnicianNotFound = "Imaging technician not found.";
            public const string DeviceRequired = "Please select an X-ray device.";
            public const string ExposureOutOfRange = "Exposure must be 60–90 kV, 4–15 mA and 0.05–20 seconds.";
            public const string ImageCountInvalid = "Number of images must be between 1 and 10.";
            public const string ImagingTypeNotSupported = "The X-ray device cannot take {0}. Please upload the images by hand.";
            public const string RequestNotOpen = "Cannot capture because the imaging request is {0}.";
            public const string CaptureAlreadyRunning = "A capture is already running for this imaging request.";
            public const string CaptureNotFound = "Capture not found.";
            public const string CaptureNotRunning = "Cannot cancel because the capture is {0}.";
            public const string SimulatorUnavailable = "The X-ray device is not reachable. Please try again later.";
            public const string SimulatorRejected = "The X-ray device refused the capture: {0}";
            public const string CaptureStarted = "Capture started.";
            public const string CaptureCancelled = "Capture cancelled.";
            public const string ResultNotFound = "Image not found.";
            public const string CannotViewResult = "You do not have permission to view this image.";
            public const string HistoryStatusInvalid = "Status must be Completed or Cancelled.";
            public const string HistoryDateRangeInvalid = "The start date must not be after the end date.";
            public const string ReviewStatusInvalid = "Status must be Pending, Approved, Retake or Cancelled.";
            public const string CannotReviewRequest = "You do not have permission to review this imaging request.";
            public const string ReviewNotCompleted = "Cannot review because the imaging request is {0}.";
            public const string NothingToReview = "There is no image waiting for review.";
            public const string ReviewApproved = "Images approved.";
            public const string RetakeReasonRequired = "Please enter retake reason.";
            public const string RetakeReasonInvalid = "Retake reason is invalid. Please check again.";
            public const string ReviewNoteInvalid = "Nhận xét kết quả chụp tối đa 1000 ký tự.";
            public const string RetakeRequested = "Retake requested.";
            public const string UploadFilesRequired = "Please choose at least one image.";
            public const string UploadTooManyFiles = "You can upload at most 10 images at a time.";
            public const string UploadFileTypeInvalid = "{0} is not a supported image. Use .png, .jpg, .jpeg or .dcm.";
            public const string UploadFileTooLarge = "{0} is larger than 20 MB.";
            public const string UploadFileEmpty = "{0} is empty.";
            public const string ImagesUploaded = "Images uploaded.";
            public const string ReceiveRequestsRequired = "Please choose the imaging requests to receive.";
            public const string ReceiveOtherPatient = "Imaging requests of different patients cannot be received together.";
            public const string ReceiveNotPending = "Imaging request IR-{0} is {1} and cannot be received.";
            public const string RequestsReceived = "Imaging requests received.";
            public const string DicomFileRequired = "Please choose a DICOM file.";
            public const string DicomInvalid = "{0} is not a DICOM file OZE can read.";
            public const string DicomRejected = "{0} cannot be accepted: {1}.";
            public const string DicomAccepted = "Image accepted into the store.";
            public const string DicomOtherRequest = "{0} is for accession {1}, not for imaging request IR-{2}.";
            public const string RequestNotReceived = "Imaging request IR-{0} has not been received yet.";
            public const string NotEnoughImages = "Imaging request IR-{0} needs {1} image(s) but has {2}.";
            public const string ManualSourceRequired = "Please enter the image source.";
            public const string ManualTextTooLong = "{0} must be at most {1} characters.";
            public const string ManualFileTypeInvalid = "{0} is not a JPG/PNG image or a .dcm file.";
            public const string ManualReadableDicom = "{0} is a readable DICOM file; upload it as a DICOM file.";
            public const string ManualDuplicate = "{0} has already been uploaded.";
            public const string ManualTooMany = "Imaging request IR-{0} needs only {1} more image(s).";
            public const string ManualFieldsMismatch = "The entered details do not match the request: {0}.";
            public const string ManualImagesAccepted = "Images linked to the request.";
            public const string ImageNotFound = "Image not found in imaging request IR-{0}.";
            public const string ImageLocked = "Imaging request IR-{0} has been sent to the doctor; its images can no longer be removed.";
            public const string ImageRemoved = "Image removed from the store.";
            public const string ConsoleFieldsRequired = "Please enter the patient ID, patient name and accession number.";
            public const string ConsoleBirthDateInvalid = "Birth date must be yyyy-mm-dd.";
            public const string ConsoleServiceUnknown = "There is no sample picture for imaging service {0}.";
            public const string ConsoleDeviceCannotTake = "Device {0} cannot take {1}.";
            public const string ConsolePatientIdInvalid = "Patient ID must be BN followed by 6 digits (e.g. BN000283).";
            public const string ConsolePatientNameInvalid = "Patient name must be letters only, at most {0} characters.";
            public const string ConsoleAccessionInvalid = "Accession number must be IR- followed by the request number (e.g. IR-130).";
            public const string ConsoleAreaTooLong = "Area must be at most {0} characters.";
        }

        public static class InvoiceMessage
        {
            public const string PatientRequired = "Please select a patient.";
            public const string PatientNotFound = "Patient not found.";
            public const string ItemsRequired = "Please add at least one invoice item.";
            public const string AmountTooLarge = "Amount must be between 0 and 1,000,000,000.";
            public const string UnitPriceFromCatalog = "The unit price of a service comes from the service catalog and cannot be changed.";
            public const string PlanPackageTotalFromPlan = "The package total comes from the treatment plan and cannot be changed.";
            public const string PlanPackageTotalRequired =
                "Plan invoice needs Items, or TotalAmount greater than 0, or a treatment plan EstimatedTotalCost greater than 0.";
            public const string PlanPackageTotalInvalid = "Plan package total must be greater than 0.";
            public const string PlanPackageRequiresTreatmentPlan =
                "Package total without Items requires a TreatmentPlanId.";
            public const string ServiceNameRequired = "Please enter service name.";
            public const string QuantityInvalid = "Quantity must be a whole number from 1 to 999.";
            public const string UnitPriceInvalid = "Unit price must be greater than or equal to 0.";
            public const string DiscountInvalid = "Discount amount is invalid.";
            public const string DiscountExceedsTotal = "Discount amount cannot exceed the invoice total.";
            public const string AppointmentNotFound = "Appointment not found.";
            public const string AppointmentPatientMismatch = "The appointment does not belong to this patient.";
            public const string TreatmentPlanNotFound = "Treatment plan not found.";
            public const string TreatmentPlanPatientMismatch = "The treatment plan does not belong to this patient.";
            public const string StageNotFound = "Treatment plan stage not found.";
            public const string StagePlanMismatch = "The treatment plan stage does not belong to the selected treatment plan.";
            public const string ServiceNotFound = "Service not found.";
            public const string OpenInvoiceExistsForAppointment = "An open invoice already exists for this appointment.";
            public const string OpenInvoiceExistsForTreatmentPlan = "An open invoice already exists for this treatment plan.";
            public const string InvoiceCreated = "Invoice has been created.";
            public const string InvoiceUpdated = "Invoice has been updated.";
            public const string InvoiceCancelled = "Invoice has been cancelled.";
            public const string InvoiceNotFound = "Invoice not found.";
            public const string InvoiceNotCancellable = "Invoice cannot be cancelled because a confirmed payment exists.";
            public const string InvoiceAlreadyCancelled = "Invoice is already cancelled.";
            public const string InvoiceNotUpdatable = "Invoice cannot be updated in its current state.";
            public const string InvoiceUpdateEmpty = "Please provide notes, discount, or items to update.";
            public const string InvoiceConcurrencyConflict = "Invoice was modified by another user. Please reload and try again.";
            public const string AccessDenied = "You do not have access to this invoice.";
            public const string CollectionInvalid = "Collection must be received, paid or partial.";
        }

        public static class PaymentMessage
        {
            public const string InvoiceNotFound = "Invoice not found.";
            public const string InvoiceNotPayable = "Payments cannot be recorded on this invoice.";
            public const string AmountInvalid = "Payment amount must be greater than 0.";
            public const string AmountExceedsRemaining = "Payment amount exceeds the remaining balance.";
            public const string MethodInvalid = "Payment method must be one of: CASH, BANK_TRANSFER, QR_TRANSFER.";
            public const string StatusInvalid = "Payment status must be one of: PENDING, CONFIRMED, FAILED, REFUNDED.";
            public const string PaymentNotFound = "Payment not found.";
            public const string PaymentNotPending = "Only pending payments can be confirmed.";
            public const string PaymentNotConfirmable = "Payment cannot be confirmed.";
            public const string TransactionReferenceDuplicate = "Transaction reference already exists.";
            public const string PaymentRecorded = "Payment has been recorded.";
            public const string PaymentConfirmed = "Payment has been confirmed.";
            public const string AccessDenied = "You do not have access to this payment.";
            public const string ConcurrencyConflict = "Payment data was modified by another user. Please reload and try again.";
            public const string ConfirmAtCashier = "This payment belongs to a cashier receipt. Confirm it on the cashier screen.";
        }

        public static class RefundMessage
        {
            public const string InvoiceNotFound = "Invoice not found.";
            public const string InvoiceNotRefundable = "Refunds cannot be requested on this invoice.";
            public const string RequestNotFound = "Refund request not found.";
            public const string ReasonRequired = "Please enter a reason.";
            public const string AmountInvalid = "Refund amount must be greater than 0.";
            public const string RequestedAmountTooHigh = "The amount asked for cannot be more than the amount paid.";
            public const string TypeInvalid = "Request type must be one of: Refund, Adjustment.";
            public const string StatusInvalid = "Refund request status must be one of: Pending, Approved, Rejected, Processed.";
            public const string WorkDoneAmountRequired = "Work-done amount is required before approval.";
            public const string WorkDoneAmountInvalid = "Work-done amount is invalid.";
            public const string WorkDoneExceedsPaid = "Work-done amount cannot exceed confirmed paid amount.";
            public const string RequestNotPending = "Only pending refund requests can be processed.";
            public const string RequestNotApproved = "Only approved refund requests can be paid out.";
            public const string RequestPaidOut = "Refund has been paid out.";
            public const string PendingRequestExists = "A pending refund request already exists for this invoice.";
            public const string PaymentInvalid = "Payment does not belong to this invoice or is not confirmed.";
            public const string RejectionReasonRequired = "Please enter a rejection reason.";
            public const string RequestCreated = "Refund request has been created.";
            public const string RequestApproved = "Refund request has been approved.";
            public const string RequestRejected = "Refund request has been rejected.";
            public const string RequestProcessed = "Refund request has been marked as processed.";
            public const string WorkDoneUpdated = "Work-done amount has been updated.";
            public const string NoConfirmedPayments = "There are no confirmed payments to refund.";
            public const string ConcurrencyConflict = "Refund request was modified by another user. Please reload and try again.";
        }

        public static class ReportMessage
        {
            public const string DateRangeInvalid = "Report date range is invalid. 'From' must be on or before 'To'.";
            public const string DateRangeTooLarge = "Report date range cannot exceed 366 days.";
            public const string DailyRetrieved = "Daily invoice report has been retrieved.";
            public const string OverviewRetrieved = "Invoice overview report has been retrieved.";
            public const string SeriesRangeTooLarge = "Revenue chart range cannot exceed 31 days.";
            public const string SeriesRetrieved = "Revenue by day has been retrieved.";
        }

        public static class ScheduleMessage
        {
            public const string DateRangeInvalid = "'FromDate' must be on or before 'ToDate'.";
            public const string DateRangeTooLarge = "Date range cannot exceed 62 days.";
            public const string StaffProfileNotFound = "Your staff profile was not found.";
            public const string DoctorsRetrieved = "Doctors on duty have been retrieved.";
            public const string ShiftsRetrieved = "Your shifts have been retrieved.";
        }

        public static class LeaveRequestMessage
        {
            public const string NotFound = "Leave request not found.";
            public const string StaffNotFound = "Your staff profile was not found.";
            public const string SlotInvalid = "Slot must be Morning, Afternoon or empty for the whole day.";
            public const string ReasonRequired = "Please enter the reason for the leave.";
            public const string DateInPast = "Leave can only be requested for a future shift.";
            public const string NoShiftToLeave = "You have no shift in that time to take leave from.";
            public const string ShiftAlreadyStarted = "A shift in that time has already started.";
            public const string AlreadyRequested = "You already have a pending or approved leave request for that time.";
            public const string NotOwner = "You can only cancel your own leave request.";
            public const string NotPending = "This leave request has already been decided.";
            public const string RejectReasonRequired = "Please enter the reason for rejecting.";
            public const string SubstituteRequired = "These shifts have booked appointments. Choose a substitute or reschedule the appointments first.";
            public const string SubstituteNotFound = "Substitute staff not found or inactive.";
            public const string SubstituteSamePerson = "The substitute must be another staff member.";
            public const string SubstituteWrongRole = "The substitute must have the same role.";
            public const string SubstituteBusy = "The substitute already has a shift or leave in that time.";
            public const string SubstituteNotContacted = "The substitute has no shift that day. Confirm they were contacted and can come in.";
            public const string Created = "Leave request has been sent.";
            public const string Cancelled = "Leave request has been cancelled.";
            public const string Approved = "Leave request has been approved.";
            public const string Rejected = "Leave request has been rejected.";
        }

        public static class CareMessage
        {
            public const string ExaminationNotFound = "Examination not found.";
            public const string NoFollowUp = "This examination has no follow-up to contact the patient about.";
            public const string OutcomeInvalid = "Outcome must be Booked, CallBack, Unreachable or Declined.";
            public const string CallBackDateRequired = "Please choose the day to call the patient back (today or later).";
            public const string ContactRecorded = "Call result has been recorded.";
            public const string ReconciliationFutureDate = "A day can be reconciled only once it has started.";
            public const string ReconciliationDone = "This day has already been reconciled.";
            public const string ReconciliationOpenSessions = "Some cash drawers of this day are still open. Close them before reconciling.";
            public const string ReconciliationNoteRequired = "There is a cash difference, cash outside the drawers or a transfer still waiting. Please explain in the notes.";
            public const string ReconciliationConfirmed = "The day has been reconciled.";
        }

        public static class CashSessionMessage
        {
            public const string NoOpenSession = "You have no open cash session. Open one first.";
            public const string AlreadyOpen = "You already have an open cash session.";
            public const string NotFound = "Cash session not found.";
            public const string NotOwner = "You can only view your own cash sessions.";
            public const string OpeningCashInvalid = "Opening cash cannot be negative.";
            public const string ExpenseAmountInvalid = "Expense amount must be greater than 0.";
            public const string ExpenseDescriptionRequired = "Please enter what the money was spent on.";
            public const string ExpenseCategoryInvalid = "Expense category must be Supplies or Other.";
            public const string ExpenseNotFound = "Expense not found in your open session.";
            public const string ExpenseExceedsCash = "The expense is larger than the cash in the drawer.";
            public const string CountedCashInvalid = "Counted cash cannot be negative.";
            public const string DifferenceNoteRequired = "The counted cash differs from the expected cash. Please explain in the notes.";
            public const string HandoverInvalid = "The person receiving the hand-over must be another active receptionist.";
            public const string StatusInvalid = "Status must be Open or Closed.";
            // {0} receptionist, {1} opened at (clinic time)
            public const string AnotherSessionOpen = "{0} still has a cash session open since {1}. It must be closed before a new one is opened.";
            public const string SessionChanged = "This is not your open cash session any more. Reload the page.";
            public const string FiguresChanged = "The system figures changed while you were counting. Reload and count again.";
            public const string DenominationsInvalid = "Each banknote must be a valid face value with a count from 0 to 9999.";
            public const string DenominationsMismatch = "The banknote count does not add up to the counted cash.";
            public const string TransferNoteRequired = "The checked transfers differ from the confirmed transfers. Please explain in the notes.";
            public const string NoPreviousSession = "No cash session was closed earlier today.";
            public const string Opened = "Cash session has been opened.";
            public const string ExpenseAdded = "Expense has been recorded.";
            public const string ExpenseRemoved = "Expense has been removed.";
            public const string Closed = "Cash session has been closed and handed over.";
        }

        // Cashier pages (Thanh toán, Theo đợt, Ghi nhận thu tiền)
        public static class CashierMessage
        {
            public const string PatientNotFound = "Patient not found.";
            public const string NothingOwed = "This patient owes nothing now.";
            public const string PlanNotFound = "Treatment plan not found.";
            public const string PlanNotOpen = "This treatment plan is not agreed yet or is closed.";
            public const string NoLines = "Add at least one item to the receipt.";
            public const string ItemNotOnLine = "An item picked is not part of this visit or session.";
            public const string ItemAlreadyPaid = "An item picked is already paid or waiting for a transfer.";
            public const string ItemAmountMismatch = "The amount must be the total of the items picked.";
            public const string AmountInvalid = "Amount must be a whole number greater than 0.";
            public const string KindInvalid = "Unknown receipt line.";
            public const string WrongPatient = "An item of the receipt does not belong to this patient.";
            public const string WrongPlan = "The treatment session does not belong to this plan.";
            public const string NotCollectable = "This treatment session cannot take money now.";
            public const string OverCeiling = "The amount is more than what is still owed.";
            public const string ReceiptNotFound = "Receipt not found.";
            public const string ReceiptNotPending = "Only a receipt waiting for confirmation can be confirmed or rejected.";
            public const string VisitHasNoServices = "This visit has no service to collect.";
            public const string ReceiptCodeFailed = "Could not create a receipt code. Please try again.";
            public const string ReceiptSaved = "Receipt has been recorded.";
            public const string ReceiptConfirmed = "Receipt has been confirmed.";
            public const string ReceiptRejected = "Receipt has been rejected.";
            public const string ReceiptNotEditable = "Only a transfer receipt still waiting for the money can be changed. The money may have arrived already: reload the receipt.";
            public const string ReceiptEdited = "Receipt has been changed.";
            public const string ReasonRequired = "Please enter a reason.";
            public const string ReferenceRequired = "Enter the bank transaction code after checking the bank statement.";
            public const string ReferenceUsed = "This bank transaction code has already been recorded on another receipt.";
            public const string ReceiptNotVoidable = "Only a receipt already taken can be undone.";
            public const string ShiftClosed = "The shift that took this receipt is closed. Report it to the manager.";
            public const string ShiftStillOpen = "The shift that took this receipt is still open. Undo it instead.";
            public const string NotYourReceipt = "Only the receptionist who took this receipt can undo it.";
            public const string AlreadyReported = "This receipt has already been reported to the manager.";
            public const string ReceiptUndone = "Receipt has been undone.";
            public const string ReceiptReported = "The mistake has been reported to the manager.";
            public const string StatusInvalid = "Receipt status must be CONFIRMED, PENDING, FAILED, VOIDED, REFUNDED or REPORTED.";
            public const string DebtAgeInvalid = "Debt age must be lt7, 7to30 or gt30.";
            public const string DebtDateRangeInvalid = "From date must be on or before to date.";
        }

        public static class PaymentWarningMessage
        {
            public const string OutstandingBalance = "Patient has outstanding invoice balance.";
            public const string ExaminationCompleted = "Examination completed successfully.";
            public const string ExaminationCompletedWithWarnings =
                "Examination completed successfully with payment warnings.";
        }
    }
}


