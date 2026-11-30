import { leaveMessage } from "../utils/constants/shift";
import api from "./api";
import { call } from "./receptionService";

// The signed-in staff member's own shifts and leave requests (api/schedules/my, api/leave-requests/my).

export const LEAVE_SLOTS = [
    { value: "", label: "Cả ngày" },
    { value: "Morning", label: "Ca sáng" },
    { value: "Afternoon", label: "Ca chiều" },
];

export const leaveSlotText = (slot) => LEAVE_SLOTS.find((option) => option.value === (slot ?? ""))?.label ?? "";

export const LEAVE_STATUS = {
    Pending: { label: "Chờ duyệt", badge: "badge-warning" },
    Approved: { label: "Đã duyệt", badge: "badge-success" },
    Rejected: { label: "Từ chối", badge: "badge-danger" },
    Cancelled: { label: "Đã rút", badge: "badge-neutral" },
};

// A shift starting before 12:00 belongs to the morning, the same rule as the backend
export const slotOfShift = (shiftStart) => (shiftStart < "12:00" ? "Morning" : "Afternoon");

// The two shifts of a clinic day (value = slotOfShift of a shift in it)
export const SHIFT_SESSIONS = [
    { value: "Morning", label: "Ca sáng", start: "08:00", end: "12:00" },
    { value: "Afternoon", label: "Ca chiều", start: "13:00", end: "17:00" },
];

// "Ca sáng" / "Ca chiều" of a shift ({ start: "08:00" })
export const shiftLabel = (shift) => SHIFT_SESSIONS.find((session) => session.value === slotOfShift(shift.start))?.label ?? `${shift.start} – ${shift.end}`;

export const getMyShifts = ({ fromDate, toDate }, config = {}) => call(() => api.get("/api/schedules/my", { ...config, params: { fromDate, toDate } }));

export const getMyLeaveRequests = ({ page = 1, pageSize = 20 } = {}) =>
    call(() => api.get("/api/leave-requests/my", { params: { pageNumber: page, pageSize } }));

// Failure messages of the backend in Vietnamese (the page shows its own text on success)
const withLeaveMessage = async (request) => {
    const result = await call(request);
    return { ...result, message: leaveMessage(result.message) };
};

export const createLeaveRequest = ({ leaveDate, slot, reason }) =>
    withLeaveMessage(() => api.post("/api/leave-requests", { leaveDate, slot: slot || null, reason }));

export const cancelLeaveRequest = (id) => withLeaveMessage(() => api.post(`/api/leave-requests/${id}/cancel`));

// Clock in / clock out on one of the signed-in staff member's own shifts of today (any role)
export const startMyShift = (shiftId) => call(() => api.post(`/api/schedules/my/${shiftId}/start`));

export const endMyShift = (shiftId) => call(() => api.post(`/api/schedules/my/${shiftId}/end`));
