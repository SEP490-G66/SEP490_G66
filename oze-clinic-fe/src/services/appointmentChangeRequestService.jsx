import api from "./api";
import { call } from "./receptionService";

// "Xin đổi / huỷ lịch" (AppointmentChangeRequestsController). A patient cannot move or cancel a visit the clinic
// arranged (a treatment session, a follow-up booked by the front desk): they send a request, the front desk calls
// back, changes it with its usual tools and records what it did.
// A request: { id, type (Reschedule|Cancel), status (Pending|Rescheduled|Cancelled|Kept|Withdrawn), reason,
// preferredTimes [string], note, createdAt, handledAt, handlerNote, patientId, patientCode, patientName,
// patientPhoneNumber, appointmentId, appointmentCode, treatmentPlanStageId, visitDate, timeSlotStart, timeSlotEnd,
// visitTitle, doctorName, planName, stageNumber, totalStages, isFollowUp }.

export const CHANGE_REQUEST_TYPE = { RESCHEDULE: "Reschedule", CANCEL: "Cancel" };
// WAITING_DOCTOR: the visit is cancelled and the doctor in charge decides about the session the patient does not want
export const CHANGE_REQUEST_STATUS = {
    PENDING: "Pending",
    WAITING_DOCTOR: "WaitingDoctor",
    RESCHEDULED: "Rescheduled",
    CANCELLED: "Cancelled",
    KEPT: "Kept",
    WITHDRAWN: "Withdrawn",
};
// What the doctor decided (DoctorDecision)
export const DOCTOR_DECISION = { KEEP_SESSION: "KeepSession", CANCEL_SESSION: "CancelSession", STOP_PLAN: "StopPlan" };

const MESSAGES = [
    [/choose the visit/i, "Chọn lần đến cần đổi."],
    [/Visit not found/i, "Không tìm thấy lần đến này."],
    [/booked this appointment yourself/i, "Lịch này do bạn tự đặt, bạn có thể tự đổi hoặc huỷ."],
    [/can no longer be changed/i, "Lần đến này không còn đổi được."],
    [/reschedule or cancel/i, "Chọn đổi lịch hoặc huỷ."],
    [/give a reason/i, "Chọn hoặc nhập lý do."],
    [/Reason must be at most/i, "Lý do tối đa 200 ký tự."],
    [/Note must be at most/i, "Ghi chú tối đa 500 ký tự."],
    [/at most 3 preferred times/i, "Tối đa 3 giờ mong muốn."],
    [/already sent a request/i, "Bạn đã gửi yêu cầu cho lần đến này, lễ tân sẽ gọi cho bạn."],
    [/Request not found/i, "Không tìm thấy yêu cầu."],
    [/already been handled/i, "Yêu cầu này đã được xử lý."],
    [/choose what was done/i, "Chọn kết quả xử lý."],
    [/Patient profile not found/i, "Tài khoản chưa được liên kết với hồ sơ bệnh nhân."],
    [/not waiting for the doctor/i, "Yêu cầu này không còn chờ bác sĩ xử lý."],
    [/sent to another doctor/i, "Yêu cầu này được gửi cho bác sĩ khác."],
    [/keep the session, cancel the session or stop the plan/i, "Chọn phương án xử lý."],
    [/result of your review/i, "Nhập kết quả đánh giá và tư vấn."],
    [/last session left/i, "Đây là buổi cuối cùng còn lại: chọn kế hoạch hoàn thành hay ngừng điều trị."],
    [/has a deposit/i, "Buổi này có tiền đặt cọc. Xử lý hoàn tiền trước khi huỷ buổi."],
    [/Only a session not started yet/i, "Chỉ huỷ được buổi chưa bắt đầu."],
    [/already completed or cancelled/i, "Kế hoạch đã hoàn thành hoặc đã huỷ."],
    [/still in progress/i, "Có buổi đang làm dở, hoàn thành buổi đó trước khi ngừng kế hoạch."],
];

const translate = (response) => {
    if (response.success || !response.message) return response;
    const match = MESSAGES.find(([pattern]) => pattern.test(response.message));
    return match ? { ...response, message: match[1] } : response;
};

const PATIENT_CALL = { skipErrorPage: true };
const listOf = (response) => (response.success ? { ...response, data: response.data ?? [] } : response);

// ---- Patient ----

// patientId: null = the account holder, otherwise one of their dependents
export const getMyChangeRequests = async (patientId = null) =>
    listOf(
        translate(
            await call(() =>
                api.get("/api/appointment-change-requests/my", patientId === null ? PATIENT_CALL : { ...PATIENT_CALL, params: { PatientId: patientId } }),
            ),
        ),
    );

// target: { appointmentId } or { treatmentPlanStageId }. type: CHANGE_REQUEST_TYPE. preferredTimes: ["07/12 · Sáng"].
// stopTreatment: cancelling a treatment session the patient does not want any more (not just this date).
export const sendChangeRequest = async ({ appointmentId = null, treatmentPlanStageId = null, type, reason, preferredTimes = [], note = "", stopTreatment = false }) => {
    const response = translate(
        await call(() =>
            api.post(
                "/api/appointment-change-requests",
                { appointmentId, treatmentPlanStageId, type, reason: reason.trim(), preferredTimes, note: note.trim() || null, stopTreatment },
                PATIENT_CALL,
            ),
        ),
    );
    return response.success ? { ...response, message: "Đã gửi yêu cầu. Lễ tân sẽ gọi cho bạn để sắp xếp." } : response;
};

export const withdrawChangeRequest = async (id) => {
    const response = translate(await call(() => api.post(`/api/appointment-change-requests/${id}/withdraw`, null, PATIENT_CALL)));
    return response.success ? { ...response, message: "Đã rút yêu cầu." } : response;
};

// ---- Front desk ----

// status: a CHANGE_REQUEST_STATUS or "" for every request
export const getChangeRequests = async (status = "") =>
    listOf(translate(await call(() => api.get("/api/appointment-change-requests", { params: status ? { status } : {} }))));

// outcome: RESCHEDULED | CANCELLED | KEPT. note: what was agreed with the patient. A request to stop a treatment
// session cancelled here goes to the doctor in charge (WAITING_DOCTOR).
export const resolveChangeRequest = async (id, { outcome, note = "" }) => {
    const response = translate(await call(() => api.post(`/api/appointment-change-requests/${id}/resolve`, { outcome, note: note.trim() || null })));
    return response.success ? { ...response, message: "Đã ghi nhận, bệnh nhân sẽ nhận được thông báo." } : response;
};

// Money of the plan the session belongs to: { paidAmount, outstandingAmount, sessionDeposit }
export const getChangeRequestFinance = async (id) => translate(await call(() => api.get(`/api/appointment-change-requests/${id}/finance`)));

// ---- Doctor ----

// Requests to stop a treatment session waiting for the signed-in doctor
export const getWaitingDoctorRequests = async () => listOf(translate(await call(() => api.get("/api/appointment-change-requests/waiting-doctor"))));

// decision: DOCTOR_DECISION. note: result of the review (required). planOutcome: "Completed" | "Cancelled" when the
// session cancelled is the last one left.
export const decideChangeRequest = async (id, { decision, note, planOutcome = null }) => {
    const response = translate(await call(() => api.post(`/api/appointment-change-requests/${id}/decide`, { decision, note: note.trim(), planOutcome })));
    return response.success ? { ...response, message: "Đã lưu quyết định. Bệnh nhân và lễ tân sẽ nhận được thông báo." } : response;
};
