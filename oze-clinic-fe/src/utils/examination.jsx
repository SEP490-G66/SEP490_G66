import { QUEUE_STATUS } from "./messages";

// Queue number box colours: amber while the patient is called, blue when selected otherwise (e.g. being examined).
export const queueNumberTone = (status, selected) => {
    if (!selected) return "bg-surface-muted text-ink";
    return status === QUEUE_STATUS.CALLED ? "bg-warning text-on-primary" : "bg-primary text-on-primary";
};

// Only one patient can be called in, present or examined at a time.
const BUSY = [QUEUE_STATUS.CALLED, QUEUE_STATUS.ATTENDED, QUEUE_STATUS.IN_EXAMINATION];
export const isQueueBusy = (items) => items.some((item) => BUSY.includes(item.status));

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

// ---------- Step 3: treatment plan ("Phương án điều trị") ----------
// A planned service: { id, serviceId, name, status (PLAN_SERVICE_STATUS key), typeId (the service type chosen once for all
// its sessions; "" = not chosen or a service without types), typeLocked (the type the patient booked: shown, not changed),
// quantity (how many times the type is done, e.g. 2 teeth pulled), sessions: [session] }.
// The same service, and the same type, can be in the plan more than once (e.g. two teeth).
// A session: { id, title, typeId, date ("yyyy-mm-dd" or ""), cost (its share of the service's cost, VND; null = not known),
// note, status (PLAN_SESSION_STATUS key), doctorId (the doctor who is to do it, as a string; "" = the doctor making the plan) }.
// The service's cost comes from the price list. Its sessions share it evenly, unless the doctor types a session's cost
// (costEdited): that session keeps it and the others share what is left. The sessions may not cost more than the service.

export const newPlanSession = (id) => ({ id, title: "", typeId: "", date: "", cost: null, costEdited: false, duration: "", note: "", status: "pending", doctorId: "" });

// Quantity of a type with a unit (TreatmentPlanConstants.MinQuantity / MaxQuantity)
export const PLAN_QUANTITY = { MIN: 1, MAX: 99 };

// Total planned cost of some sessions (sessions without a cost count as 0).
export const sessionsCost = (sessions) => sessions.reduce((total, session) => total + (Number.isFinite(session.cost) ? session.cost : 0), 0);

// 1.000.000 over 3 sessions -> [333.333, 333.333, 333.334]: even shares in whole đồng, the remainder on the last session,
// so the shares always add up to the total (as PlanCostCalculator on the backend).
export const splitCost = (total, count) => {
    if (!Number.isFinite(total) || count < 1) return [];
    const share = Math.floor(total / count);
    return Array.from({ length: count }, (_, index) => (index === count - 1 ? total - share * (count - 1) : share));
};

// A service's treatment template (ServiceSessionTemplate on the backend): at most 20 sessions, content up to 200 characters
export const SESSION_TEMPLATE_LIMITS = { sessions: 20, content: 200 };

// 2.500.000 at 30% / 30% / 40% -> [750.000, 750.000, 1.000.000]: each share rounded down to thousands of đồng, the
// remainder on the last session that collects something (a 0% session stays free), so the shares always add up to the
// total. Percents adding up to 0 split evenly.
export const splitByPercent = (total, percents) => {
    if (!Number.isFinite(total) || !percents.length) return [];
    const sum = percents.reduce((all, percent) => all + percent, 0);
    if (sum <= 0) return splitCost(total, percents.length);
    const shares = percents.map((percent) => Math.floor((total * percent) / sum / 1000) * 1000);
    const last = percents.findLastIndex((percent) => percent > 0);
    shares[last] += total - shares.reduce((all, share) => all + share, 0);
    return shares;
};

// The sessions of a template, to fill in a planned service: the content as the session's name and the template's percent
// (its cost is worked out by priceSessions). template: [{ content, percent }]; typeId: the service's type.
export const templateSessions = (template, idPrefix, typeId = "") =>
    template.map((item, index) => ({ ...newPlanSession(`${idPrefix}-${index + 1}`), title: item.content, percent: item.percent, typeId }));

// The chosen type of a planned service (null = none chosen, or a service without types)
export const planTypeOf = (service, typeOptions = []) => typeOptions.find((option) => option.id === service.typeId) ?? null;

// Cost of a planned service: its type's price × the quantity; a service without types costs its own price × the quantity
// (null when unknown or no type chosen yet). basePrice: the service's own price.
export const serviceCost = (service, typeOptions = [], basePrice = null) => {
    const quantity = Number(service.quantity) || 0;
    if (!typeOptions.length) return basePrice == null ? null : basePrice * quantity;
    const type = planTypeOf(service, typeOptions);
    return type ? type.price * quantity : null;
};

// A session done, being done or cancelled keeps its cost
const isFixedSession = (session) => Boolean(session.lockReason) || session.status === "done";

// The cost of a service is planned for the service as a whole (total, null = not known). Each stage keeps a share of it
// (the backend bills by stage): the fixed sessions and the ones the doctor priced keep their cost, and what is left of
// the total is split over the other sessions: by the template's percents when they all come from the service's
// template (see templateSessions), evenly otherwise (as PlanCostCalculator on the backend).
export const priceSessions = (service, total) => {
    const even = service.sessions.filter((session) => !isFixedSession(session) && !session.costEdited);
    if (!even.length) return service;
    const set = sessionsCost(service.sessions.filter((session) => isFixedSession(session) || session.costEdited));
    const left = Math.max(0, total - set);
    const costs =
        total == null
            ? []
            : even.every((session) => session.percent != null)
              ? splitByPercent(left, even.map((session) => session.percent))
              : splitCost(left, even.length);
    let next = 0;
    return {
        ...service,
        sessions: service.sessions.map((session) => (isFixedSession(session) || session.costEdited ? session : { ...session, cost: costs[next++] ?? null })),
    };
};

// How much the sessions of a service cost over its price (0 when within it or the price is not known)
export const sessionsOverPrice = (service, total) => (total == null ? 0 : Math.max(0, sessionsCost(service.sessions) - total));

// How much the sessions of a service cost under its price (0 when they make it up, or the price is not known): however many
// sessions there are, they must cost the whole service
export const sessionsUnderPrice = (service, total) =>
    total == null || !service.sessions.length ? 0 : Math.max(0, total - sessionsCost(service.sessions));

// Sessions loaded from a saved plan: when their shares are not the even split, the doctor set them, so they are kept
export const markEditedCosts = (service) => {
    const open = service.sessions.filter((session) => !isFixedSession(session));
    const even = splitCost(sessionsCost(open), open.length);
    const edited = open.some((session, index) => session.cost !== even[index]);
    return edited ? { ...service, sessions: service.sessions.map((session) => (isFixedSession(session) ? session : { ...session, costEdited: true })) } : service;
};

// Cost per service and in total, and the number of sessions, for "Tóm tắt phương án". Each cost is counted once: the
// service's cost is the sum of its sessions' shares.
export const planSummary = (services) => {
    const perService = services.map((service) => ({ id: service.id, name: service.name, cost: sessionsCost(service.sessions), sessions: service.sessions.length }));
    return {
        perService,
        total: perService.reduce((total, service) => total + service.cost, 0),
        sessions: perService.reduce((total, service) => total + service.sessions, 0),
    };
};

// Errors before the plan can be sent: every service needs a session and, when it has types (typeOptionsOf), a chosen type
// and a quantity of 1–99; every session a content and a planned date that is not past and
// not before an earlier session's date (the backend's rule, in treatment order across services). today: "yyyy-mm-dd".
// Returns { services, types, quantities: { [id]: message }, sessions: { [sessionId]: { title?, date? } }, count }.
// priceOf(service): the service's cost from the price list (null = not known); the sessions may not cost more than it.
export const validatePlan = (services, typeOptionsOf = () => [], today = "", priceOf = () => null) => {
    const errors = { services: {}, types: {}, quantities: {}, sessions: {}, count: 0 };
    let previousDate = "";
    services.forEach((service) => {
        if (!service.sessions.length) {
            errors.services[service.id] = "Thêm ít nhất một buổi điều trị.";
            errors.count += 1;
        }
        const over = sessionsOverPrice(service, priceOf(service));
        if (over > 0) {
            errors.services[service.id] = `Tổng chi phí các buổi vượt giá dịch vụ ${over.toLocaleString("vi-VN")} ₫. Giảm chi phí của một buổi.`;
            errors.count += 1;
        }
        const under = sessionsUnderPrice(service, priceOf(service));
        if (under > 0) {
            errors.services[service.id] = `Tổng chi phí các buổi còn thiếu ${under.toLocaleString("vi-VN")} ₫ so với giá dịch vụ. Tăng chi phí của một buổi.`;
            errors.count += 1;
        }
        if (typeOptionsOf(service).length > 0 && !service.typeId) {
            errors.types[service.id] = "Chọn loại dịch vụ.";
            errors.count += 1;
        }
        const quantity = Number(service.quantity);
        if (!(Number.isInteger(quantity) && quantity >= PLAN_QUANTITY.MIN && quantity <= PLAN_QUANTITY.MAX)) {
            errors.quantities[service.id] = `Số lượng từ ${PLAN_QUANTITY.MIN} đến ${PLAN_QUANTITY.MAX}.`;
            errors.count += 1;
        }
        // The service's next session to do (not done, not locked) needs its planned date; later ones may wait for it to be done
        const firstOpen = service.sessions.find((session) => session.status !== "done");
        const needsDate = firstOpen && !firstOpen.lockReason ? firstOpen.id : null;
        service.sessions.forEach((session) => {
            const sessionErrors = {};
            if (!session.title.trim()) sessionErrors.title = "Nhập nội dung điều trị.";
            if (session.id === needsDate && !session.date) sessionErrors.date = "Nhập ngày dự kiến cho buổi đầu tiên chưa làm.";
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

// ---------- Step 4: treatment ----------
// A procedure done today (TreatmentStageProcedures): { id, name, unit (PROCEDURE_UNITS), quantity, createdAt (ISO) }.
// The doctor types it; it is not picked from the service catalog. It records what was done, not money: the session costs
// what its service costs in the plan.

// Units a procedure is counted in (the backend accepts only these: TreatmentPlanConstants.ProcedureUnits)
export const PROCEDURE_UNITS = ["Răng", "Hàm", "Lần", "Buổi", "Gói", "Trụ", "Phim", "Bộ", "Ống", "Cái"];
export const PROCEDURE_LIMITS = { name: 300, description: 500, quantity: 1000, unitPrice: 1_000_000_000, result: 2000 };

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

// Today's work of a visit: for each service of the plan, its next session not done (sessions of one service go in
// order, different services can be done the same day), and the sessions already done today. today: "yyyy-mm-dd".
export const todayTreatmentSessions = (services, today) =>
    services.flatMap((service, serviceIndex) => {
        const all = planSessionList([service]).map((session) => ({ ...session, serviceIndex: serviceIndex + 1 }));
        const doneToday = all.filter((session) => session.status === "done" && session.actualDate === today);
        const next = all.find((session) => session.status !== "done");
        return next ? [...doneToday, next] : doneToday;
    });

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
