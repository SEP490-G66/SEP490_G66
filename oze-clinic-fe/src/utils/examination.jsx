import { icd10Name } from "./icd10Dental";
import { QUEUE_STATUS } from "./messages";

// Queue number box colours: amber while the patient is called, blue when selected otherwise (e.g. being examined).
export const queueNumberTone = (status, selected) => {
    if (!selected) return "bg-surface-muted text-ink";
    return status === QUEUE_STATUS.CALLED ? "bg-warning text-on-primary" : "bg-primary text-on-primary";
};

// Only one patient can be called in or examined at a time.
export const isQueueBusy = (items) => items.some((item) => item.status === QUEUE_STATUS.CALLED || item.status === QUEUE_STATUS.IN_EXAMINATION);

const pad = (value) => String(value).padStart(2, "0");

// 754 s -> "12:34", 3723 s -> "1:02:03"
export const formatElapsed = (totalSeconds) => {
    const seconds = Math.max(0, Math.floor(totalSeconds));
    const hours = Math.floor(seconds / 3600);
    const minutes = Math.floor((seconds % 3600) / 60);
    const rest = `${pad(minutes)}:${pad(seconds % 60)}`;
    return hours > 0 ? `${hours}:${rest}` : rest;
};

// "09:12" from a timestamp (ms).
export const formatClockTime = (timestamp) => {
    const date = new Date(timestamp);
    return `${pad(date.getHours())}:${pad(date.getMinutes())}`;
};

// Exam chart rows (FDI numbers), each split at the midline: [patient's right half, left half].
export const ADULT_CHART = {
    upper: [[18, 17, 16, 15, 14, 13, 12, 11], [21, 22, 23, 24, 25, 26, 27, 28]],
    lower: [[48, 47, 46, 45, 44, 43, 42, 41], [31, 32, 33, 34, 35, 36, 37, 38]],
};

export const CHILD_CHART = {
    upper: [[55, 54, 53, 52, 51], [61, 62, 63, 64, 65]],
    lower: [[85, 84, 83, 82, 81], [71, 72, 73, 74, 75]],
};

// Patients up to this age open on the primary-teeth chart.
export const CHILD_CHART_MAX_AGE = 12;

const PERMANENT_POSITIONS = ["", "Răng cửa giữa", "Răng cửa bên", "Răng nanh", "Răng cối nhỏ 1", "Răng cối nhỏ 2", "Răng cối lớn 1", "Răng cối lớn 2", "Răng khôn"];
const PRIMARY_POSITIONS = ["", "Răng cửa giữa sữa", "Răng cửa bên sữa", "Răng nanh sữa", "Răng cối sữa 1", "Răng cối sữa 2"];
const QUADRANTS = ["", "hàm trên phải", "hàm trên trái", "hàm dưới trái", "hàm dưới phải"];

// 11–48 (positions 1–8) or 51–85 (positions 1–5).
export const isValidToothCode = (code) => {
    if (!Number.isInteger(code)) return false;
    const quadrant = Math.floor(code / 10);
    const position = code % 10;
    if (quadrant >= 1 && quadrant <= 4) return position >= 1 && position <= 8;
    if (quadrant >= 5 && quadrant <= 8) return position >= 1 && position <= 5;
    return false;
};

export const isPrimaryTooth = (code) => Math.floor(code / 10) >= 5;

// 36 -> "Răng cối lớn 1 · hàm dưới trái"
export const toothLabel = (code) => {
    if (!isValidToothCode(code)) return "";
    const quadrant = Math.floor(code / 10);
    const position = code % 10;
    const name = isPrimaryTooth(code) ? PRIMARY_POSITIONS[position] : PERMANENT_POSITIONS[position];
    return `${name} · ${QUADRANTS[isPrimaryTooth(code) ? quadrant - 4 : quadrant]}`;
};

// ["O", "D"] -> "O, D"
export const surfacesText = (surfaces) => (surfaces?.length ? surfaces.join(", ") : "Cả răng");

export const CHART_TYPE = { ADULT: "adult", CHILD: "child" };

// "K02.1" -> "Sâu ngà răng" ("" when the code is not in the dental ICD-10 list, utils/icd10Dental).
export const icdName = icd10Name;

// ---------- Step 3: treatment plan ----------
// A planned service: { id, serviceId, name, status (PLAN_SERVICE_STATUS key), typeId (the service type chosen once for all
// its sessions; "" = not chosen or a service without types), typeLocked (the type the patient booked: shown, not changed),
// costManual (the doctor typed the service's cost: cost is that total, no longer the price list price), cost (that total),
// sessions: [session] }. The same service, and the same type, can be in the plan more than once (e.g. two teeth).
// A session: { id, title, typeId, date ("yyyy-mm-dd" or ""), cost (VND, null = not set), note, status (PLAN_SESSION_STATUS key),
// doctorId (the doctor who is to do it, as a string; "" = the doctor making the plan) }.

export const newPlanSession = (id) => ({ id, title: "", typeId: "", date: "", cost: null, duration: "", note: "", status: "pending", doctorId: "" });

// Longest session length the backend accepts (minutes)
export const PLAN_SESSION_MAX_MINUTES = 600;

// Total planned cost of some sessions (sessions without a cost count as 0).
export const sessionsCost = (sessions) => sessions.reduce((total, session) => total + (Number.isFinite(session.cost) ? session.cost : 0), 0);

// 3.000.000 over 3 sessions -> [1.000.000, 1.000.000, 1.000.000]; each share is rounded down to a thousand and what is
// left goes to the last session, so the shares always add up to the total.
export const splitCost = (total, count) => {
    if (!Number.isFinite(total) || count < 1) return [];
    const share = Math.floor(total / count / 1000) * 1000;
    return Array.from({ length: count }, (_, index) => (index === count - 1 ? total - share * (count - 1) : share));
};

// Price list price of a planned service: the price of its type when the service has types, else the service's own
// price (null when unknown or no type chosen yet). typeOptions: the service's types; basePrice: the service's price.
export const servicePrice = (service, typeOptions = [], basePrice = null) =>
    typeOptions.length ? (typeOptions.find((option) => option.id === service.typeId)?.price ?? null) : (basePrice ?? null);

// A session done, being done or cancelled keeps its cost
const isFixedSession = (session) => Boolean(session.lockReason) || session.status === "done";

// The cost of a service is planned for the service as a whole: the doctor's figure, else the price list price (null = not
// known). Each stage still keeps a share of it (the backend bills and pays by stage), so the total less the fixed sessions'
// costs is split evenly over the other sessions. A session is not a payment instalment.
export const priceSessions = (service, price) => {
    const total = service.costManual ? service.cost : price;
    const open = service.sessions.filter((session) => !isFixedSession(session));
    if (!open.length) return service;
    const costs = total == null ? [] : splitCost(Math.max(0, total - sessionsCost(service.sessions.filter(isFixedSession))), open.length);
    let next = 0;
    return { ...service, sessions: service.sessions.map((session) => (isFixedSession(session) ? session : { ...session, cost: costs[next++] ?? null })) };
};

// True when the sessions' costs do not add up to the price list price (the doctor changed the service's cost)
export const costsEdited = (sessions, price) => price == null || sessionsCost(sessions) !== price;

// Cost per service and in total, and the number of sessions, for "Tóm tắt kế hoạch". Each cost is counted once: the
// service's cost is the sum of its sessions' shares.
export const planSummary = (services) => {
    const perService = services.map((service) => ({ id: service.id, name: service.name, cost: sessionsCost(service.sessions), sessions: service.sessions.length }));
    return {
        perService,
        total: perService.reduce((total, service) => total + service.cost, 0),
        sessions: perService.reduce((total, service) => total + service.sessions, 0),
    };
};

// Errors before the plan can be sent: every service needs a session and, when it has types (typeOptionsOf), a chosen type;
// every session a content and a planned date that is not past and
// not before an earlier session's date (the backend's rule, in treatment order across services). today: "yyyy-mm-dd".
// Returns { services: { [id]: message }, types: { [id]: message }, sessions: { [sessionId]: { title?, date? } }, count }.
export const validatePlan = (services, typeOptionsOf = () => [], today = "") => {
    const errors = { services: {}, types: {}, sessions: {}, count: 0 };
    let previousDate = "";
    services.forEach((service) => {
        if (!service.sessions.length) {
            errors.services[service.id] = "Thêm ít nhất một buổi điều trị.";
            errors.count += 1;
        }
        if (typeOptionsOf(service).length > 0 && !service.typeId) {
            errors.types[service.id] = "Chọn loại dịch vụ.";
            errors.count += 1;
        }
        service.sessions.forEach((session) => {
            const sessionErrors = {};
            if (!session.title.trim()) sessionErrors.title = "Nhập nội dung điều trị.";
            const minutes = Number(session.duration);
            if (session.duration && (minutes < 1 || minutes > PLAN_SESSION_MAX_MINUTES)) sessionErrors.duration = `Thời lượng từ 1 đến ${PLAN_SESSION_MAX_MINUTES} phút.`;
            // A session done, being done or cancelled keeps its date, even one already past
            if (session.date && session.status !== "done" && !session.lockReason) {
                if (today && session.date < today) sessionErrors.date = "Ngày dự kiến không được ở quá khứ.";
                else if (previousDate && session.date < previousDate) sessionErrors.date = "Ngày dự kiến phải sau hoặc bằng ngày của buổi trước.";
            }
            if (session.date) previousDate = session.date;
            if (Object.keys(sessionErrors).length) {
                errors.sessions[session.id] = sessionErrors;
                errors.count += Object.keys(sessionErrors).length;
            }
        });
    });
    return errors;
};

// "400.000" -> 400000; empty -> null. For the money inputs (plan session cost, treatment item price).
export const parseMoney = (text) => {
    const digits = String(text ?? "").replace(/\D/g, "");
    return digits ? Number(digits) : null;
};

// ---------- Step 4: treatment ----------
// A procedure done today (TreatmentStageProcedures): { id, name, unit (PROCEDURE_UNITS), quantity, unitPrice (VND), createdAt (ISO) }.
// The doctor types it; it is not picked from the service catalog. Its amount is quantity × unitPrice.

// Units a procedure is counted in (the backend accepts only these: TreatmentPlanConstants.ProcedureUnits)
export const PROCEDURE_UNITS = ["Răng", "Hàm", "Lần", "Buổi", "Gói", "Trụ", "Phim", "Bộ", "Ống", "Cái"];
export const PROCEDURE_LIMITS = { name: 300, quantity: 1000, result: 2000 };

export const procedureAmount = (item) => (Number.isFinite(item.quantity) && Number.isFinite(item.unitPrice) ? item.quantity * item.unitPrice : 0);

// "Chi phí thực tế" of the session: the sum of its procedures' amounts
export const proceduresTotal = (items) => items.reduce((total, item) => total + procedureAmount(item), 0);

// Every session of the plan in treatment order, with its service: { ...session, serviceName, serviceIndex (1-based), number
// (1-based in its service), sessionCount (of its service), service }.
export const planSessionList = (services) =>
    services.flatMap((service, serviceIndex) =>
        service.sessions.map((session, sessionIndex) => ({
            ...session,
            serviceName: service.name,
            serviceIndex: serviceIndex + 1,
            number: sessionIndex + 1,
            sessionCount: service.sessions.length,
            service,
        }))
    );

// Sessions done out of all planned sessions (today's counts once it is finished, not while in progress).
export const planProgress = (services) => {
    const sessions = services.flatMap((service) => service.sessions);
    return { done: sessions.filter((session) => session.status === "done").length, total: sessions.length };
};

// Sessions still to do after today's: the choices for "Buổi tiếp theo".
export const upcomingPlanSessions = (services, currentSessionId) =>
    planSessionList(services).filter((session) => session.status !== "done" && session.id !== currentSessionId);

// Session treated in this visit: the one already picked if it is still in the plan, else the first one not done.
export const currentTreatmentSessionId = (plan, draft) => {
    const sessions = planSessionList(plan.services);
    if (sessions.some((session) => session.id === draft.sessionId)) return draft.sessionId;
    return sessions.find((session) => session.status !== "done")?.id ?? "";
};


// ---------- Step 5: prescription ----------
// A prescribed medicine, as PrescriptionItems (F-EXM-06): { id, medicationName, dosage ("625mg"), frequency ("Ngày 2 lần"),
// duration ("5 ngày"), quantity (1..1000 or null), instructions ("Uống sau ăn") }. Contraindications are not computed here:
// the system does not know what a medicine contains, the AI check returns them as { [itemId]: message }.

export const PRESCRIPTION_LIMITS = { medicationName: 300, dosage: 100, frequency: 200, duration: 100, instructions: 500, notes: 500, quantityMax: 1000 };

// "10"; no quantity -> "—".
export const quantityText = (item) => (item.quantity ? String(item.quantity) : "—");

// "Ngày 2 lần · 5 ngày · Uống sau ăn" (empty parts left out); nothing -> "—".
export const usageText = (item) => [item.frequency, item.duration, item.instructions].map((part) => part?.trim()).filter(Boolean).join(" · ") || "—";

const TEXT_FIELDS = ["medicationName", "dosage", "frequency", "duration", "instructions"];

// Errors of one medicine in the add / edit dialog: { medicationName?, dosage?, frequency?, duration?, quantity?, instructions?, count }.
export const validatePrescriptionItem = (item) => {
    const errors = {};
    TEXT_FIELDS.forEach((field) => {
        if ((item[field] ?? "").trim().length > PRESCRIPTION_LIMITS[field]) errors[field] = `Tối đa ${PRESCRIPTION_LIMITS[field]} ký tự.`;
    });
    if (!item.medicationName.trim()) errors.medicationName = "Nhập tên thuốc.";
    if (item.quantity != null && (!Number.isInteger(item.quantity) || item.quantity < 1 || item.quantity > PRESCRIPTION_LIMITS.quantityMax))
        errors.quantity = "Số lượng từ 1 đến 1.000.";
    return { ...errors, count: Object.keys(errors).length };
};
