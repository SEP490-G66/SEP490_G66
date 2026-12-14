import { generatePath } from "react-router-dom";
import api from "./api";
import { call } from "./receptionService";
import { getSessionRole } from "./sessionStore";
import { USER_ROLES } from "@/utils/messages";
import { ROUTES, getPaymentHistoryRoute, getTreatmentPlanRoute } from "@/utils/routes";

// In-app notifications of the signed-in user, every role (NotificationsController: api/notifications).
// Every call returns the ApiResponse shape ({ success, message, data, errors }).

export const NOTIFICATION_PAGE_SIZE = 20;

const { PATIENT, DOCTOR, DENTAL_IMAGING_TECHNICIAN, RECEPTIONIST, CLINIC_MANAGER } = USER_ROLES;

// Page to open for a notification, by the backend's ReferenceType (NotificationConstants.Reference) and the user's role.
// A function gets the ReferenceId. Missing: the header says the content cannot be opened. Every page here is one the
// role may open (ROLE_ROUTES): the detail page when there is one for that role, otherwise the list it is in.
// The doctor's pages for appointments, treatment plans and imaging orders are not built (ComingSoonPage): the doctor
// works on them in "Khám bệnh" and reads films in "Duyệt kết quả chụp".
// Not a detail page on purpose: the cash handover detail opens only for the receptionist who closed the shift (the one
// told is the receiver), and "Thu tiền" of a patient is reached from the list, where that patient is on top.
const withId = (path) => (id) => `${path}?${new URLSearchParams({ id })}`;

const REFERENCE_PAGES = {
    Appointment: {
        [PATIENT]: (id) => generatePath(ROUTES.APPOINTMENT_DETAIL, { appointmentId: id }),
        [DOCTOR]: ROUTES.DOCTOR_EXAMINATION,
        [RECEPTIONIST]: ROUTES.RECEPTION_APPOINTMENTS,
    },
    ImagingRequest: {
        [DENTAL_IMAGING_TECHNICIAN]: ROUTES.TECHNICIAN_IMAGING_REQUESTS,
        [DOCTOR]: ROUTES.DOCTOR_IMAGING_REVIEWS,
    },
    // The patient uploads in "Phim và tài liệu"; the doctor reads the files in the visit
    DocumentRequest: {
        [PATIENT]: ROUTES.DOCUMENTS,
        [DOCTOR]: ROUTES.DOCTOR_EXAMINATION,
    },
    Examination: {
        [PATIENT]: (id) => generatePath(ROUTES.MEDICAL_RECORD_DETAIL, { examinationId: id }),
        [DOCTOR]: ROUTES.DOCTOR_IMAGING_REVIEWS,
        // A follow-up day set by the doctor: the front desk books the time in "Nhắc tái khám"
        [RECEPTIONIST]: ROUTES.RECEPTION_FOLLOW_UPS,
    },
    TreatmentPlan: {
        [PATIENT]: (id) => getTreatmentPlanRoute(id),
        [DOCTOR]: ROUTES.DOCTOR_EXAMINATION,
    },
    // "Chi tiết hoá đơn" (ReferenceId = invoice id); the instalment page only knows plans paid in periods
    Invoice: {
        [PATIENT]: (id) => getPaymentHistoryRoute(id),
        [RECEPTIONIST]: ROUTES.RECEPTION_INVOICE_LIST,
    },
    // ReferenceId: a payment id (patient) or a receipt code (staff). SePay results and confirming by hand are in
    // "Quản lý phiếu thu"; a receipt reported to the manager is checked in the day's reconciliation.
    Payment: {
        [PATIENT]: ROUTES.PAYMENT_HISTORY,
        [RECEPTIONIST]: ROUTES.RECEPTION_RECEIPTS,
        [CLINIC_MANAGER]: ROUTES.ADMIN_RECONCILIATION,
    },
    RefundRequest: {
        [PATIENT]: ROUTES.REFUND_REQUESTS,
        [CLINIC_MANAGER]: withId(ROUTES.ADMIN_REFUNDS),
        [RECEPTIONIST]: ROUTES.RECEPTION_REFUNDS,
    },
    LeaveRequest: {
        [DOCTOR]: ROUTES.WORK_SCHEDULE,
        [DENTAL_IMAGING_TECHNICIAN]: ROUTES.WORK_SCHEDULE,
        [RECEPTIONIST]: ROUTES.WORK_SCHEDULE,
        [CLINIC_MANAGER]: withId(ROUTES.ADMIN_LEAVE_REQUESTS),
    },
    WorkShift: {
        [DOCTOR]: ROUTES.WORK_SCHEDULE,
        [DENTAL_IMAGING_TECHNICIAN]: ROUTES.WORK_SCHEDULE,
        [RECEPTIONIST]: ROUTES.WORK_SCHEDULE,
        [CLINIC_MANAGER]: ROUTES.ADMIN_WORK_SHIFTS,
    },
    AppointmentChangeRequest: {
        [PATIENT]: ROUTES.APPOINTMENTS,
        [RECEPTIONIST]: ROUTES.RECEPTION_CHANGE_REQUESTS,
        [DOCTOR]: ROUTES.DOCTOR_STOP_REQUESTS,
    },
    // A patient sent to the desk to pay: the list, where the patient is on top with only the urgent lines to tick
    CashierPatient: {
        [RECEPTIONIST]: ROUTES.RECEPTION_PAYMENTS,
    },
    CashSession: {
        [RECEPTIONIST]: ROUTES.RECEPTION_CASH_HANDOVER,
        [CLINIC_MANAGER]: ROUTES.ADMIN_RECONCILIATION,
    },
};

const relatedPathOf = (referenceType, referenceId) => {
    const page = REFERENCE_PAGES[referenceType]?.[getSessionRole()];
    if (typeof page !== "function") return page ?? null;
    return referenceId ? page(referenceId) : null;
};

// The header reads { id, title, content, createdAt, isRead, relatedPath }.
export const toNotification = (item) => ({
    id: item.id,
    title: item.title,
    content: item.message,
    createdAt: item.createdAt,
    isRead: item.isRead,
    referenceType: item.referenceType ?? null,
    referenceId: item.referenceId ?? null,
    relatedPath: relatedPathOf(item.referenceType, item.referenceId),
});

// data: { items, page, pageSize, totalItems, totalPages, unreadCount }
export const getNotifications = async ({ page = 1, pageSize = NOTIFICATION_PAGE_SIZE } = {}) => {
    const response = await call(() => api.get("/api/notifications", { params: { page, pageSize } }));
    if (!response.success) return response;
    const data = response.data ?? {};
    return {
        ...response,
        data: {
            items: (data.items ?? []).map(toNotification),
            page: data.page ?? page,
            pageSize: data.pageSize ?? pageSize,
            totalItems: data.totalItems ?? 0,
            totalPages: Math.max(1, data.totalPages ?? 1),
            unreadCount: data.unreadCount ?? 0,
        },
    };
};

// data: { unreadCount } for the three calls below
export const markNotificationAsRead = (id) => call(() => api.post(`/api/notifications/${id}/read`));

export const markAllNotificationsAsRead = () => call(() => api.post("/api/notifications/read-all"));

export const getUnreadNotificationCount = () => call(() => api.get("/api/notifications/unread-count"));
