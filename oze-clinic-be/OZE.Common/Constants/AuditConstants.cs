namespace OZE.Common.Constants
{
    public static class AuditConstants
    {
        // Action is at most 50 characters, see AuditLogConfiguration
        public const string AppointmentCreated = "APPOINTMENT_CREATED";
        public const string AppointmentConfirmed = "APPOINTMENT_CONFIRMED";
        public const string AppointmentCancelled = "APPOINTMENT_CANCELLED";
        public const string AppointmentAutoNoShow = "APPOINTMENT_AUTO_NO_SHOW";
        public const string AppointmentAutoExpired = "APPOINTMENT_AUTO_EXPIRED";
        public const string AppointmentCheckedIn = "APPOINTMENT_CHECKED_IN";
        // Closed by the end-of-day job (no-show or cancelled)
        public const string AppointmentClosedEndOfDay = "APPOINTMENT_CLOSED_END_OF_DAY";
        public const string AppointmentRescheduled = "APPOINTMENT_RESCHEDULED";
        public const string AppointmentExtended = "APPOINTMENT_EXTENDED";
        public const string AppointmentPriorityChanged = "APPOINTMENT_PRIORITY_CHANGED";
        public const string AppointmentExaminationStarted = "APPOINTMENT_EXAMINATION_STARTED";
        public const string AppointmentCompleted = "APPOINTMENT_COMPLETED";
        public const string AppointmentExamFeeChanged = "APPOINTMENT_EXAM_FEE_CHANGED";
        public const string AppointmentNoShow = "APPOINTMENT_NO_SHOW";
        public const string AppointmentDoctorReassigned = "APPOINTMENT_DOCTOR_REASSIGNED";
        // A booking made without an account was linked to an existing record, or its provisional record made real, at check-in
        public const string AppointmentPatientResolved = "APPOINTMENT_PATIENT_RESOLVED";
        // The examination was finished and the patient sent to the minor surgery room's queue (the visit stays open)
        public const string AppointmentReferredMinorSurgery = "APPOINTMENT_REFERRED_MINOR_SURGERY";
        // The surgery doctor finished the minor surgery: its procedures are on the visit invoice and the visit is completed
        public const string MinorSurgeryCompleted = "MINOR_SURGERY_COMPLETED";
        // A patient called too many times and never there left the examination queue as no-show
        public const string QueueNoShow = "QUEUE_NO_SHOW";
        // The receptionist changed the priority of a patient waiting in a queue (examination, imaging or minor surgery)
        public const string QueuePriorityChanged = "QUEUE_PRIORITY_CHANGED";
        public const string QueueCalledOutOfOrder = "QUEUE_CALLED_OUT_OF_ORDER";
        public const string ShiftStarted = "STAFF_SHIFT_STARTED";
        public const string ShiftAutoAbsent = "STAFF_SHIFT_AUTO_ABSENT";
        public const string ShiftEnded = "STAFF_SHIFT_ENDED";
        public const string ShiftReopened = "STAFF_SHIFT_REOPENED";
        public const string ShiftBulkCreated = "STAFF_SHIFT_BULK_CREATED";
        public const string AppointmentNoShowReverted = "APPOINTMENT_NO_SHOW_REVERTED";
        public const string PatientAccountDeactivated = "PATIENT_ACCOUNT_DEACTIVATED";
        public const string PatientAccountActivated = "PATIENT_ACCOUNT_ACTIVATED";
        public const string StaffScheduleEntity = "StaffSchedule";
        public const string UserAccountEntity = "UserAccount";
        public const string AppointmentEntity = "Appointment";
        public const string QueueEntryEntity = "QueueEntry";
        public const string ExaminationEntity = "Examination";

        public const string InvoiceEntity = "Invoice";
        public const string PaymentEntity = "Payment";
        public const string RefundRequestEntity = "RefundAdjustmentRequest";

        public const string InvoiceCreated = "INVOICE_CREATED";
        public const string InvoiceUpdated = "INVOICE_UPDATED";
        public const string InvoiceCancelled = "INVOICE_CANCELLED";

        public const string PaymentRecorded = "PAYMENT_RECORDED";
        public const string PaymentConfirmed = "PAYMENT_CONFIRMED";

        // Cashier pages: the receipt code is the entity id of a receipt
        public const string TreatmentPlanEntity = "TreatmentPlan";
        public const string ReceiptEntity = "Receipt";
        public const string ReceiptRecorded = "RECEIPT_RECORDED";
        public const string ReceiptConfirmed = "RECEIPT_CONFIRMED";
        public const string ReceiptRejected = "RECEIPT_REJECTED";
        public const string ReceiptVoided = "RECEIPT_VOIDED";
        public const string ReceiptReported = "RECEIPT_REPORTED";
        public const string ReceiptEdited = "RECEIPT_EDITED";

        public const string RefundRequested = "REFUND_REQUESTED";
        public const string RefundWorkDoneSet = "REFUND_WORK_DONE_SET";
        public const string RefundApproved = "REFUND_APPROVED";
        public const string RefundRejected = "REFUND_REJECTED";
        public const string RefundProcessed = "REFUND_PROCESSED";


        public const string ExaminationFollowUpSet = "EXAMINATION_FOLLOW_UP_SET";
        public const string ExaminationAddendumAdded = "EXAMINATION_ADDENDUM_ADDED";
        public const string AppointmentFollowUpScheduled = "APPOINTMENT_FOLLOW_UP_SCHEDULED";
        public const string FollowUpReminded = "FOLLOW_UP_REMINDED";

        public const string LeaveRequestEntity = "LeaveRequest";
        public const string LeaveRequested = "LEAVE_REQUESTED";
        public const string LeaveCancelled = "LEAVE_CANCELLED";
        public const string LeaveApproved = "LEAVE_APPROVED";
        public const string LeaveRejected = "LEAVE_REJECTED";

        public const string CashSessionEntity = "CashSession";
        public const string DebtReminded = "DEBT_REMINDED";
        public const string PatientDebtEntity = "PatientDebt";
        public const string CashSessionOpened = "CASH_SESSION_OPENED";
        public const string CashExpenseAdded = "CASH_EXPENSE_ADDED";
        public const string CashExpenseRemoved = "CASH_EXPENSE_REMOVED";
        public const string CashSessionClosed = "CASH_SESSION_CLOSED";

        public const string FollowUpContactRecorded = "FOLLOW_UP_CONTACT_RECORDED";
        public const string DailyReconciled = "DAILY_RECONCILED";
        public const string ReconciliationEntity = "DailyReconciliation";
        public const string SystemConfigUpdated = "SYSTEM_CONFIG_UPDATED";
        public const string ClinicClockChanged = "CLINIC_CLOCK_CHANGED";
        public const string SystemConfigEntity = "SystemConfiguration";

        // Service catalog (clinic manager). A variant's entries use the service entity with the id "serviceId/variantId"
        public const string ServiceEntity = "Service";
        public const string ServiceCreated = "SERVICE_CREATED";
        public const string ServiceUpdated = "SERVICE_UPDATED";
        public const string ServiceSessionTemplateUpdated = "SERVICE_SESSION_TEMPLATE_UPDATED";
        public const string ServiceActivated = "SERVICE_ACTIVATED";
        public const string ServiceDeactivated = "SERVICE_DEACTIVATED";
        public const string ServiceVariantCreated = "SERVICE_VARIANT_CREATED";
        public const string ServiceVariantUpdated = "SERVICE_VARIANT_UPDATED";
        public const string ServiceVariantActivated = "SERVICE_VARIANT_ACTIVATED";
        public const string ServiceVariantDeactivated = "SERVICE_VARIANT_DEACTIVATED";
    }
}
