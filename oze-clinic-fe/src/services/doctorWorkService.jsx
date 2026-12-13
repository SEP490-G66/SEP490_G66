import api from "./api";
import { callPatient, getExamWorkspace } from "./examinationService";
import { getMyShifts } from "./myScheduleService";
import { call } from "./receptionService";
import { formatClock, getClinicToday } from "../utils/format";
import { addDays, mondayOf } from "../utils/calendar";
import { GENDER_LABELS, QUEUE_STATUS } from "../utils/messages";
import { serverNow } from "@/services/clinicTimeService";

// Doctor's "Tổng quan". Every call returns the ApiResponse shape ({ success, message, data, errors }).
// Real API: the room of the shift (GET api/doctor-room) and this week's shifts (GET api/schedules/my).

export const DOCTOR_TASK_TYPES = {
    IMAGING_REVIEW: "imaging_review",
};

const success = (data, message = null) => ({ success: true, message, data, errors: null });
const failure = (message) => ({ success: false, message, data: null, errors: null });

const ageOf = (birthDate) => {
    if (!birthDate) return null;
    const [year, month, day] = birthDate.split("-").map(Number);
    const [nowYear, nowMonth, nowDay] = getClinicToday().split("-").map(Number);
    return nowYear - year - (nowMonth < month || (nowMonth === month && nowDay < day) ? 1 : 0);
};

const listOf = (response) => (response.success ? (Array.isArray(response.data) ? response.data : (response.data?.items ?? [])) : []);
const clock = (value) => String(value ?? "").slice(0, 5);
const toShift = (item) => ({
    date: String(item.scheduleDate ?? "").slice(0, 10),
    start: clock(item.shiftStart),
    end: clock(item.shiftEnd),
    roomName: item.roomName ?? null,
    // Marked absent (approved leave)
    absent: item.isPresent === false,
});

// The shift running now, else the first one of today still to come, else the last one
const shiftOfToday = (shifts) => {
    const now = formatClock(serverNow());
    const shift =
        shifts.find((item) => item.actualStartTime && !item.actualEndTime) ??
        shifts.find((item) => now < clock(item.shiftEnd)) ??
        shifts[shifts.length - 1];
    return shift ? toShift(shift) : null;
};

const STATUS_ORDER = { IN_PROGRESS: 0, ATTENDED: 1, CALLED: 2, WAITING: 3, SKIPPED: 4 };

// A patient in the room's queue (waiting, called or being seen), as the dashboard shows it
const toQueueRow = (item) => ({
    id: item.appointmentId,
    queueNumber: item.queueNumber,
    patientName: item.patientName,
    gender: GENDER_LABELS[String(item.gender ?? "").toLowerCase()] ?? null,
    age: ageOf(item.dateOfBirth),
    appointmentTime: item.timeSlotStart ? item.timeSlotStart.slice(0, 5) : null,
    checkInAt: item.checkInAt ? formatClock(item.checkInAt) : "",
    status: item.status,
    // Patient sent to this doctor's minor surgery room after the examination
    surgery: item.queueType === "MinorSurgery",
    imagingStage: item.imagingStage ?? null,
    services: item.services?.map((service) => service.name).filter(Boolean).join(", ") || item.reason || "",
    reason: item.reason || item.services?.map((service) => service.name).join(", ") || "",
});

// Everything the doctor's dashboard shows: today's shift, numbers, the room's queue and this week's shifts.
// The page fails only when the room cannot be read; the week is left empty when the schedule cannot be read.
export const getDoctorDashboard = async () => {
    const today = getClinicToday();
    const monday = mondayOf(today);
    const [room, shifts] = await Promise.all([call(() => api.get("/api/doctor-room")), getMyShifts({ fromDate: monday, toDate: addDays(monday, 6) })]);
    if (!room.success) return room;

    const queue = room.data?.queue ?? [];
    const done = room.data?.done ?? [];
    const all = listOf(shifts).sort((a, b) => `${a.scheduleDate}${a.shiftStart}`.localeCompare(`${b.scheduleDate}${b.shiftStart}`));
    const todayShift = shiftOfToday(all.filter((item) => String(item.scheduleDate ?? "").slice(0, 10) === today));

    return success({
        today,
        shift: todayShift,
        weekStart: monday,
        week: all.map(toShift),
        weekFailed: !shifts.success,
        stats: {
            total: queue.length + done.length,
            waiting: queue.filter((item) => item.status === "WAITING" || item.status === "SKIPPED").length,
            inExamination: queue.filter((item) => ["CALLED", "ATTENDED", "IN_PROGRESS"].includes(item.status)).length,
            completed: done.length,
        },
        queue: queue.map(toQueueRow).sort((a, b) => (STATUS_ORDER[a.status] ?? 9) - (STATUS_ORDER[b.status] ?? 9)),
    });
};

// Calls the first patient in line, as the "Khám bệnh" page does (a patient at imaging is not in the queue).
export const callNextPatient = async () => {
    const workspace = await getExamWorkspace();
    if (!workspace.success) return workspace;
    const next = workspace.data.queue.find((item) => item.status === QUEUE_STATUS.WAITING || item.status === QUEUE_STATUS.SKIPPED);
    if (!next) return failure("Không còn bệnh nhân nào chờ gọi.");
    return callPatient(next.id);
};
