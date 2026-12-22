import { norm } from "./medicalRecord";
import { ROOM_TYPES } from "./constants/room";

export const QUEUE_TABS = ["kham", "xq", "tp"];

export const EMPTY_QUEUE_FILTERS = { keyword: "", room: "", state: "", priority: "" };

// Missed calls after which the receptionist must decide: keep the patient in the queue or let them leave
export const ABSENT_LIMIT = 3;

// Key of the exam room for checked-in patients without a doctor, so they never drop out of the board
export const NO_DOCTOR_KEY = "none";

const priorityOf = (value) => {
    const p = Number(value);
    return [0, 1, 2].includes(p) ? p : 0;
};

const skipsOf = (x) => Number(x.skipCount) || 0;

// Minor surgery happens after the examination (patient sent on by the doctor); Treatment is an older queue type
const TAB_OF_TYPE = { Imaging: "xq", MinorSurgery: "tp", Treatment: "tp" };

// Row state of a queue entry status. SKIPPED (missed a call, at the end of the queue) waits again, flagged absent.
// PAUSED: the examination while the patient is at imaging (shown in the exam room, not counted as waiting).
const ENTRY_STATE = {
    IN_PROGRESS: "serving",
    INPROGRESS: "serving",
    ATTENDED: "attended",
    CALLED: "called",
    WAITING: "waiting",
    SKIPPED: "waiting",
    PAUSED: "paused",
};

const entryState = (status) => ENTRY_STATE[String(status ?? "").toUpperCase()] ?? "waiting";

// Waiting in line (WAITING / SKIPPED): not called yet, not with the staff, not away at imaging
export const isWaitingRow = (row) => row.state === "waiting";

// With the staff of the room now (CALLED / ATTENDED / IN_PROGRESS): the room's current patient, not in the waiting list
const WITH_STAFF_STATES = ["called", "attended", "serving"];
export const isWithStaffRow = (row) => WITH_STAFF_STATES.includes(row.state);

// Entry statuses of a patient with the staff, to tell which technician / doctor is working the room now
const BUSY_STATUSES = ["CALLED", "ATTENDED", "IN_PROGRESS"];

const ENDED = ["Ended", "OnLeave"];

// Queue entry statuses still waiting in line: the receptionist can change their priority (the backend checks it again)
const IN_LINE = ["WAITING", "SKIPPED"];
export const canChangePriority = (row) => row.entryId != null && IN_LINE.includes(String(row.entryStatus ?? "").toUpperCase());

// Minor surgery entries belong to one doctor, so a room with two surgery doctors splits into one column each
const STAFF_QUEUES = ["MinorSurgery"];
const entryRoomKey = (e) => `${e.queueType}-${e.roomId ?? "none"}${STAFF_QUEUES.includes(e.queueType) ? `-${e.assignedStaffId ?? "none"}` : ""}`;

const EXAM_TYPE = "Examination";

// Doctors on duty by the kind of room of their shift: a minor-surgery doctor is shown under the minor-surgery room only,
// never as an exam room (otherRooms)
export const splitDoctors = (doctors) => ({
    examDoctors: doctors.filter((d) => d.roomType !== ROOM_TYPES.MINOR_SURGERY && d.roomType !== ROOM_TYPES.XRAY),
    surgeons: doctors.filter((d) => d.roomType === ROOM_TYPES.MINOR_SURGERY),
});

export const examRooms = (doctors, waiting, serving) => {
    const map = new Map();
    doctors.forEach((d) =>
        map.set(String(d.id), {
            key: String(d.id),
            tab: "kham",
            doctorId: d.id,
            name: d.room,
            staff: d.name,
            ended: ENDED.includes(d.status),
            endAt: d.endedAt ?? d.end,
            off: d.status === "NotStarted",
            // Working | NotStarted | Ended | OnLeave, shown as the room's shift badge
            duty: d.status,
            substituteFor: d.substituteFor ?? null,
            // Morning, afternoon or whole day, so two doctors sharing a room on different shifts are not read as working together
            session: d.session,
            startAt: d.start,
            shiftEnd: d.end,
            // The physical room: doctors sharing it at the same time are its chairs (groupRooms)
            roomId: d.roomId ?? null,
            // Only a doctor working now can take patients; one whose shift has not started is not a move target
            active: d.status === "Working",
            // Kinds of room the doctor works in today: a patient only moves to a doctor in the kind of room the services need
            roomTypes: d.roomTypes ?? [],
        }),
    );
    [...waiting, ...serving].forEach((x) => {
        if (!x.doctorId) {
            if (!map.has(NO_DOCTOR_KEY)) map.set(NO_DOCTOR_KEY, { key: NO_DOCTOR_KEY, tab: "kham", doctorId: null, name: null, staff: null, ended: false, active: false });
            return;
        }
        if (map.has(String(x.doctorId))) return;
        // A doctor missing from today's duty list: the shift is unknown, so never a move target
        map.set(String(x.doctorId), { key: String(x.doctorId), tab: "kham", doctorId: x.doctorId, name: x.roomName, staff: x.doctorName, ended: false, active: false });
    });
    // Patients without a doctor come last, after every named room
    return [...map.values()].sort(
        (a, b) => Number(a.key === NO_DOCTOR_KEY) - Number(b.key === NO_DOCTOR_KEY) || String(a.name ?? "~").localeCompare(String(b.name ?? "~"), "vi", { numeric: true }),
    );
};

// Imaging and minor-surgery rooms. surgeons: doctors on duty whose shift is in a minor-surgery room; each gets the room
// of their own (even with nobody in it yet), with their shift state, so they never show as an exam room
export const otherRooms = (entries, surgeons = []) => {
    const map = new Map();
    surgeons.forEach((d) => {
        if (d.roomId == null) return;
        const key = `MinorSurgery-${d.roomId}-${d.id}`;
        map.set(key, { key, tab: "tp", roomId: d.roomId, doctorId: d.id, name: d.room, staff: d.name, duty: d.status, substituteFor: d.substituteFor ?? null, session: d.session, ended: ENDED.includes(d.status), active: d.status === "Working" });
    });
    // The staff member with a patient now is the one working the room; else anyone assigned to its entries
    const busyFirst = [...entries].sort((a, b) => Number(BUSY_STATUSES.includes(b.status)) - Number(BUSY_STATUSES.includes(a.status)));
    busyFirst.forEach((e) => {
        const tab = TAB_OF_TYPE[e.queueType];
        if (!tab) return;
        const key = entryRoomKey(e);
        const known = map.get(key);
        if (!known) map.set(key, { key, tab, roomId: e.roomId, name: e.roomName, staff: e.staffName, ended: false, active: e.roomId != null });
        else if (!known.staff && e.staffName) known.staff = e.staffName;
    });
    return [...map.values()].sort((a, b) => String(a.name ?? "~").localeCompare(String(b.name ?? "~"), "vi", { numeric: true }));
};

// Time in the room of a queue entry: counted from "Có mặt", without the time away at imaging (runningSince in ms)
const roomClock = (entry) => ({
    calledAheadOf: entry?.calledAheadOf ?? null,
    clockStarted: Boolean(entry?.startedAt),
    elapsedSeconds: entry?.elapsedSeconds ?? 0,
    runningSince: entry?.runningSince ? Date.parse(entry.runningSince) : null,
});

export const examRows = (waiting, serving, entries = []) => {
    const entryOf = new Map(entries.filter((e) => e.queueType === EXAM_TYPE).map((e) => [e.appointmentId, e]));
    // A visit in service is in the exam room only while its examination entry is open: being examined, at imaging
    // (PAUSED), or back from it. Once the examination is finished (sent to minor surgery) it shows in that room's queue.
    const inService = entries.length ? serving.filter((a) => entryOf.has(a.id)) : serving;
    const inRoom = inService.map((a) => ({
        key: `s${a.id}`,
        kind: "exam",
        appointmentId: a.id,
        entryId: entryOf.get(a.id)?.id ?? null,
        entryStatus: entryOf.get(a.id)?.status ?? null,
        roomKey: a.doctorId ? String(a.doctorId) : NO_DOCTOR_KEY,
        patientName: a.patientName,
        patientCode: a.patientCode,
        patientPhoneNumber: a.patientPhoneNumber,
        allergies: a.patientAllergies ?? [],
        number: entryOf.get(a.id)?.queueNumber ?? null,
        ...roomClock(entryOf.get(a.id)),
        state: entryOf.has(a.id) ? entryState(entryOf.get(a.id).status) : "serving",
        absent: skipsOf(entryOf.get(a.id) ?? {}) > 0,
        skips: skipsOf(entryOf.get(a.id) ?? {}),
        examined: true,
        priority: priorityOf(a.priority),
        priorityReason: priorityOf(a.priority) > 0 ? (entryOf.get(a.id)?.priorityReason ?? entryOf.get(a.id)?.notes ?? null) : null,
        requiredRoomType: a.requiredRoomType ?? null,
        checkInAt: a.checkInAt,
        // The time held for the visit, for the "Quá giờ" warning (walk-ins have none)
        slotStart: a.timeSlotStart ? String(a.timeSlotStart).slice(0, 5) : null,
        slotEnd: a.timeSlotEnd ? String(a.timeSlotEnd).slice(0, 5) : null,
    }));
    const queue = waiting.map((w, index) => {
        const entry = entryOf.get(w.appointmentId);
        const priority = priorityOf(w.priority);
        return {
            key: `w${w.appointmentId}`,
            kind: "exam",
            appointmentId: w.appointmentId,
            entryId: entry?.id ?? null,
            entryStatus: entry?.status ?? null,
            roomKey: w.doctorId ? String(w.doctorId) : NO_DOCTOR_KEY,
            patientName: w.patientName,
            patientCode: w.patientCode,
            patientPhoneNumber: w.patientPhoneNumber,
            allergies: w.patientAllergies ?? [],
            number: entry?.queueNumber ?? null,
            ...roomClock(entry),
            state: ["called", "attended"].includes(entryState(entry?.status)) ? entryState(entry?.status) : "waiting",
            absent: Math.max(skipsOf(w), skipsOf(entry ?? {})) > 0,
            skips: Math.max(skipsOf(w), skipsOf(entry ?? {})),
            examined: Boolean(w.isPriorityReturn),
            priority,
            priorityReason: priority > 0 ? (w.priorityReason ?? entry?.priorityReason ?? entry?.notes ?? null) : null,
            requiredRoomType: w.requiredRoomType ?? null,
            checkInAt: w.checkInAt,
            order: index,
        };
    });
    return [...inRoom, ...queue];
};

export const entryRows = (entries) =>
    entries
        .filter((e) => TAB_OF_TYPE[e.queueType])
        .map((e) => ({
            key: `q${e.id}`,
            kind: "queue",
            entryId: e.id,
            entryStatus: e.status,
            appointmentId: e.appointmentId,
            roomKey: entryRoomKey(e),
            patientName: e.patientName,
            patientCode: e.patientCode,
            patientPhoneNumber: e.patientPhoneNumber,
            allergies: e.patientAllergies ?? [],
            number: e.queueNumber ?? null,
            ...roomClock(e),
            state: entryState(e.status),
            absent: (Number(e.skipCount) || 0) > 0,
            skips: skipsOf(e),
            priority: priorityOf(e.priority),
            priorityReason: priorityOf(e.priority) > 0 ? (e.priorityReason ?? null) : null,
            checkInAt: e.createdAt,
            // Same order as the backend (QueueOrder): priority, then missed calls, then the number
            order: (2 - priorityOf(e.priority)) * 10_000_000 + Math.min(skipsOf(e), 99) * 100_000 + (Number(e.queueNumber) || 0),
        }));

const STATE_RANK = { serving: 0, attended: 1, called: 2, waiting: 3, paused: 4 };

export const orderRows = (rows, rooms) => {
    const roomIndex = new Map(rooms.map((r, i) => [r.key, i]));
    const sorted = [...rows].sort(
        (a, b) =>
            (roomIndex.get(a.roomKey) ?? 999) - (roomIndex.get(b.roomKey) ?? 999) ||
            STATE_RANK[a.state] - STATE_RANK[b.state] ||
            (a.order ?? 0) - (b.order ?? 0),
    );
    const seen = new Map();
    return sorted.map((row) => {
        if (row.state === "serving") return { ...row, position: row.number ?? null };
        const position = (seen.get(row.roomKey) ?? 0) + 1;
        seen.set(row.roomKey, position);
        return { ...row, position: row.number ?? position };
    });
};

// Rooms worked by several doctors (or surgery doctors) at the same time become one room with a column per chair.
// Exam rooms of one physical room are grouped when their shifts overlap (a morning and an afternoon doctor stay apart);
// a room never shared stays as it is, with members [itself].
const overlaps = (a, b) => !a.startAt || !b.startAt || !a.shiftEnd || !b.shiftEnd || (a.startAt < b.shiftEnd && b.startAt < a.shiftEnd);

export const groupRooms = (rooms) => {
    const slots = [];
    const clusters = new Map();
    rooms.forEach((r) => {
        if (r.roomId == null || r.key === NO_DOCTOR_KEY) {
            slots.push([r]);
            return;
        }
        const id = `${r.tab}-${r.roomId}`;
        const own = clusters.get(id) ?? [];
        const home = own.find((c) => c.some((m) => overlaps(m, r)));
        if (home) {
            home.push(r);
        } else {
            const cluster = [r];
            own.push(cluster);
            clusters.set(id, own);
            slots.push(cluster);
        }
    });
    return slots.map((members) => {
        if (members.length === 1) return { ...members[0], members };
        const chairs = [...members].sort((a, b) => String(a.startAt ?? "").localeCompare(String(b.startAt ?? "")) || String(a.staff ?? "").localeCompare(String(b.staff ?? ""), "vi"));
        const first = chairs[0];
        const sessions = new Set(chairs.map((m) => m.session).filter(Boolean));
        // The room is working while one of its doctors is; otherwise it shows the state of its first chair
        const duty = chairs.some((m) => m.duty === "Working") ? "Working" : first.duty;
        return {
            key: `room:${first.tab}-${first.roomId}-${first.key}`,
            tab: first.tab,
            roomId: first.roomId,
            name: first.name,
            staff: chairs.map((m) => m.staff).filter(Boolean).join(", "),
            session: sessions.size === 1 ? [...sessions][0] : sessions.size ? "day" : undefined,
            duty,
            substituteFor: chairs.length === 1 ? first.substituteFor : null,
            ended: chairs.every((m) => m.ended),
            active: chairs.some((m) => m.active),
            members: chairs,
        };
    });
};

export const waitingCount = (rows, roomKey) => rows.filter((r) => r.roomKey === roomKey && isWaitingRow(r)).length;

// Missed the call ABSENT_LIMIT times: the receptionist asks whether the patient still waits (the clinic's Queue.MaxSkips
// closes a patient not examined yet as "Không đến" on the next missed call)
export const needsDecision = (row) => isWaitingRow(row) && (row.skips ?? 0) >= ABSENT_LIMIT;

export const matchesQueue = (row, filters) => {
    const q = filters.keyword.trim();
    const digits = q.replace(/\D/g, "");
    // "84…" typed as a full number becomes "0…"; a run of digits from the middle still matches as typed
    const local = digits.replace(/^84/, "0");
    const phone = String(row.patientPhoneNumber ?? "").replace(/\D/g, "").replace(/^84/, "0");
    const phoneOk = digits.length >= 3 && (phone.includes(digits) || (local.length >= 3 && phone.includes(local)));
    const keywordOk = !q || norm(row.patientName).includes(norm(q)) || norm(row.patientCode).includes(norm(q)) || phoneOk;
    return keywordOk && (!filters.room || row.roomKey === filters.room) && (!filters.state || (filters.state === "absent" ? row.absent || (row.skips ?? 0) > 0 : row.state === filters.state)) && (!filters.priority || String(row.priority) === filters.priority);
};
