import { formatDate, formatTime, formatTimeRange, formatWeekday, getClinicDateTimeParts, getClinicToday } from "./format";
import { imagingTypeLabel } from "./imagingRequest";
import { APPOINTMENT_STATUS, MEDICAL_RECORD_ADDENDUM_TYPE, MEDICAL_RECORD_HISTORY_GROUPS, MEDICAL_RECORD_TEXT, PAYMENT_HISTORY_STATUS, PLAN_STATUS } from "./messages";

const CLINIC = { name: "Nha khoa OZE" };
const GENDER = { Male: "Nam", Female: "Nữ" };
const NO_VALUE = "—";

const PLAN_STATUS_MAP = { Proposed: "proposed", Approved: "active", InProgress: "active", Completed: "done", Cancelled: "stopped", Superseded: "superseded", Rejected: "rejected" };
const STAGE_COMPLETED = "Completed";
const STAGE_IN_PROGRESS = "InProgress";
const STAGE_CANCELLED = "Cancelled";
const CHART_KIND = {
    Caries: { kind: "caries", st: "condition" },
    Filled: { kind: "filling", st: "done" },
    Crown: { kind: "crown", st: "done" },
    Implant: { kind: "implant", st: "done" },
    Denture: { kind: "denture", st: "done" },
    Missing: { kind: "missing", st: "missing" },
    Healthy: { kind: "healthy", st: "healthy" },
};
const dashboardStatus = (status) => ({ Proposed: PLAN_STATUS.PROPOSED, Approved: PLAN_STATUS.IN_PROGRESS, InProgress: PLAN_STATUS.IN_PROGRESS })[status] ?? null;

const UPCOMING_STATUSES = [APPOINTMENT_STATUS.PENDING, APPOINTMENT_STATUS.CONFIRMED];

const toNumber = (value) => Number(value) || 0;
const list = (value) => (Array.isArray(value) ? value : []);
const clinicDate = (value) => (value ? getClinicDateTimeParts(new Date(value)).date : "");
const clinicTime = (value) => (value ? getClinicDateTimeParts(new Date(value)).time.slice(0, 5) : "");

const toProfile = (book) => ({
    name: book.fullName ?? "",
    dob: formatDate(book.dateOfBirth),
    gender: GENDER[book.gender] ?? "",
    phone: (book.phoneNumber ?? "").replace(/^\+84/, "0"),
    addr: book.address ?? "",
});

const followUpText = (exam) => {
    const date = formatDate(exam.followUpDate);
    if (!date && !exam.followUpNotes) return "";
    const booked = date ? ` · ${exam.followUpBooked ? MEDICAL_RECORD_TEXT.FOLLOW_UP_BOOKED : MEDICAL_RECORD_TEXT.FOLLOW_UP_NOT_BOOKED}` : "";
    return `${[date && MEDICAL_RECORD_TEXT.FOLLOW_UP_ON(date), exam.followUpNotes].filter(Boolean).join(" – ")}${booked}`;
};

// Short summary of an invoice for the visit page ("Thanh toán" card).
const toVisitInvoice = (invoice) => {
    const left = toNumber(invoice.remainingAmount);
    const paid = toNumber(invoice.paidAmount);
    const status = left <= 0 ? "paid" : paid > 0 ? "partial" : "unpaid";
    return { id: invoice.id, code: invoice.invoiceNumber ?? "", description: invoice.treatmentPlanName ?? "", amount: toNumber(invoice.finalAmount), status: PAYMENT_HISTORY_STATUS[status] };
};

// "2026-11-29 09:30": day and time of a visit, to list visits newest first. The time is the booked slot; a walk-in has
// none, so its check-in (else the exam start) is used
const visitSortKey = (exam) => `${exam.date ?? ""} ${formatTime(exam.timeSlotStart) || clinicTime(exam.checkInAt) || clinicTime(exam.startedAt)}`;

const toVisit = (exam, invoicesByAppointment) => {
    const services = list(exam.services).filter(Boolean);
    const invoices = invoicesByAppointment.get(exam.appointmentId) ?? [];
    return {
        id: exam.id,
        isoDate: exam.date ?? "",
        sortKey: visitSortKey(exam),
        code: exam.appointmentCode ?? "",
        stt: exam.queueNumber ?? null,
        date: formatDate(exam.date),
        wd: formatWeekday(exam.date),
        time: formatTimeRange(exam.timeSlotStart, exam.timeSlotEnd),
        // Recorded times of the visit (clinic time, HH:mm): check-in at the desk, then the exam start and end
        actual: { checkIn: clinicTime(exam.checkInAt), start: clinicTime(exam.startedAt), end: clinicTime(exam.completedAt) },
        service: services.join(", "),
        doctor: exam.doctorName ?? "",
        reason: exam.chiefComplaint ?? "",
        diag: list(exam.diagnoses).filter(Boolean).join("; "),
        done: services,
        notes: exam.clinicalNotes ?? "",
        addenda: list(exam.addenda).map((addendum) => ({
            type: MEDICAL_RECORD_ADDENDUM_TYPE[addendum.addendumType] ?? MEDICAL_RECORD_TEXT.ADDENDUM,
            content: addendum.content ?? "",
            date: clinicDate(addendum.createdAt),
        })),
        prescriptions: list(exam.prescriptions)
            .map((prescription) => ({ notes: prescription.notes ?? "", items: list(prescription.items) }))
            .filter((prescription) => prescription.items.length || prescription.notes),
        next: { text: followUpText(exam) },
        plans: list(exam.treatmentPlanIds),
        plan: list(exam.treatmentPlanIds)[0] ?? null,
        invoiceId: invoices[0]?.id ?? null,
        invoices: invoices.map(toVisitInvoice),
    };
};

const stageNote = (stage) => {
    if (stage.status === STAGE_COMPLETED) return MEDICAL_RECORD_TEXT.STAGE_DONE_ON(formatDate(stage.actualDate) || NO_VALUE);
    if (stage.status === STAGE_IN_PROGRESS) return MEDICAL_RECORD_TEXT.STAGE_IN_PROGRESS;
    if (stage.status === STAGE_CANCELLED) return MEDICAL_RECORD_TEXT.STAGE_CANCELLED;
    return stage.scheduledDate ? MEDICAL_RECORD_TEXT.STAGE_SCHEDULED(formatDate(stage.scheduledDate)) : MEDICAL_RECORD_TEXT.STAGE_NOT_STARTED;
};

const toStages = (stages) => {
    const sorted = [...stages].sort((a, b) => a.number - b.number);
    const nextIndex = sorted.findIndex((stage) => stage.status !== STAGE_COMPLETED && stage.status !== STAGE_CANCELLED);
    return sorted.map((stage, index) => ({
        id: stage.id,
        number: stage.number,
        name: stage.stageName || MEDICAL_RECORD_TEXT.STAGE(stage.number),
        status: stage.status === STAGE_COMPLETED ? "done" : index === nextIndex ? "next" : "todo",
        note: stageNote(stage),
        cost: toNumber(stage.estimatedCost),
        cancelled: stage.status === STAGE_CANCELLED,
        actualDate: stage.actualDate ?? null,
        scheduledDate: stage.scheduledDate ?? null,
    }));
};

const toLog = (stages, visits) =>
    stages
        .filter((stage) => stage.status === "done")
        .map((stage, index, done) => {
            const date = formatDate(stage.actualDate);
            const visit = visits.find((item) => item.date === date);
            const following = stages.find((item) => item.number > stage.number && !item.cancelled && item.status !== "done");
            return {
                date: date || NO_VALUE,
                action: `${MEDICAL_RECORD_TEXT.STAGE(stage.number)} · ${stage.name}`,
                next: index === done.length - 1 && following ? `${MEDICAL_RECORD_TEXT.STAGE(following.number)} · ${following.name}` : NO_VALUE,
                visit: visit?.id ?? null,
            };
        });

const toPlan = (plan, visits) => {
    const stages = toStages(list(plan.stages));
    const status = PLAN_STATUS_MAP[plan.status] ?? "active";
    const counted = stages.filter((stage) => !stage.cancelled);
    return {
        id: plan.id,
        examinationId: plan.examinationId,
        variant: plan.planName || MEDICAL_RECORD_TEXT.PLAN,
        description: plan.description ?? "",
        status,
        doctor: plan.doctorName ?? "",
        diag: plan.diagnosis ?? "",
        start: clinicDate(status === "proposed" ? plan.createdAt : (plan.approvedAt ?? plan.createdAt)),
        createdAt: plan.createdAt ?? "",
        sentOn: clinicDate(plan.createdAt),
        stages,
        log: toLog(stages, visits),
        total: counted.reduce((sum, stage) => sum + stage.cost, 0) || toNumber(plan.estimatedTotalCost),
    };
};

const toFilm = (film) => ({
    id: film.resultId,
    status: "concluded",
    date: clinicDate(film.createdAt),
    type: imagingTypeLabel(film.imagingType),
    area: film.targetArea ?? "",
    doctor: film.doctorName ?? "",
    result: film.doctorNotes ?? "",
    visit: film.examinationId,
    fileUrl: `/api/imaging-results/${film.resultId}/file`,
});

const toChartEntry = (entry, index) => {
    const mapped = CHART_KIND[entry.condition] ?? { kind: "finding", st: "note" };
    return {
        id: `c-${index}`,
        tooth: entry.toothNumber,
        surf: entry.surface ?? "",
        kind: mapped.kind,
        st: mapped.st,
        note: entry.notes ?? "",
        visit: entry.examinationId,
        date: formatDate(entry.date),
    };
};

const toFinding = (finding, index) => ({
    id: `f-${index}`,
    tooth: finding.toothNumber,
    surf: "",
    findingSurf: finding.surfaces ?? "",
    kind: "finding",
    st: "note",
    note: [finding.condition, finding.notes].filter(Boolean).join(" – "),
    visit: finding.examinationId,
    date: formatDate(finding.date),
});

const toHistory = (history) =>
    MEDICAL_RECORD_HISTORY_GROUPS.map((group) => ({
        key: group.key,
        title: group.title,
        items: history
            .filter((item) => item.recordType === group.type)
            .map((item) => ({
                title: item.title ?? "",
                text: item.description ?? "",
                severity: item.severity ?? "",
                date: clinicDate(item.updatedAt),
            })),
    }));

const toUpcoming = (appointments) => {
    const today = getClinicToday();
    return appointments
        .filter((item) => UPCOMING_STATUSES.includes(item.status) && String(item.appointmentDate ?? "").slice(0, 10) >= today)
        .map((item) => ({
            id: item.appointmentCode,
            date: formatDate(item.appointmentDate),
            wd: formatWeekday(item.appointmentDate),
            time: formatTimeRange(item.timeSlotStart, item.timeSlotEnd),
            service: item.serviceName,
            doctor: item.doctorName,
            stageId: item.planSession?.stageId ?? null,
            status: String(item.status).toLowerCase(),
            method: "",
        }));
};

// The plan a visit belongs to: the session done that day (same day, in one of its plans), else the plan made at the visit.
// { planId, name, status, made, stageNumber, stageName, done, total } or null
const planLinkOf = (visit, plans) => {
    const own = plans.filter((plan) => visit.plans.includes(plan.id));
    let plan = null;
    let stage = null;
    for (const item of own) {
        stage = item.stages.find((row) => row.actualDate === visit.isoDate && row.status === "done") ?? null;
        if (stage) {
            plan = item;
            break;
        }
    }
    plan ??= plans.find((item) => item.examinationId === visit.id) ?? null;
    if (!plan) return null;
    const counted = plan.stages.filter((row) => !row.cancelled);
    return {
        planId: plan.id,
        name: plan.variant,
        status: plan.status,
        made: plan.examinationId === visit.id,
        stageNumber: stage?.number ?? null,
        stageName: stage?.name ?? null,
        done: counted.filter((row) => row.status === "done").length,
        total: counted.length,
    };
};

// Money and links of each session, read from the invoices: an invoice line carries the session it is for.
// stage.invoice: { id, code, amount, paid, left } | null; stage.visitId: the visit it was done at; stage.booking: its upcoming appointment.
// plan.finance: { estimated, incurred, paid, left, notIncurred, leftInvoice } (estimated = the plan total; notIncurred = sessions with no invoice yet)
// Owed now on an invoice: for a plan, only the sessions already done (dueAmount); older responses carry remainingAmount only
const dueOf = (invoice) => toNumber(invoice.dueAmount ?? invoice.remainingAmount);

const addPlanFinance = (plan, { invoices, visits, upcoming }) => {
    const own = invoices.filter((invoice) => invoice.treatmentPlanId === plan.id);
    for (const stage of plan.stages) {
        const invoice = own.find((item) => list(item.items).some((line) => line.treatmentPlanStageId === stage.id));
        stage.invoice = invoice
            ? { id: invoice.id, code: invoice.invoiceNumber ?? "", amount: toNumber(invoice.finalAmount), paid: toNumber(invoice.paidAmount), left: dueOf(invoice) }
            : null;
        stage.visitId = stage.actualDate ? (visits.find((visit) => visit.isoDate === stage.actualDate && visit.plans.includes(plan.id))?.id ?? null) : null;
        stage.booking = upcoming.find((item) => item.stageId === stage.id) ?? null;
    }
    const sum = (key) => own.reduce((total, invoice) => total + toNumber(invoice[key]), 0);
    const owing = own.find((invoice) => dueOf(invoice) > 0);
    // The plan invoice lists every session; the backend tells which part is for sessions not done yet
    const notInvoiced = plan.stages.filter((stage) => !stage.cancelled && !stage.invoice).reduce((total, stage) => total + stage.cost, 0);
    const notDone = sum("notIncurredAmount");
    plan.finance = {
        estimated: plan.total,
        incurred: sum("finalAmount") - notDone,
        paid: sum("paidAmount"),
        left: own.reduce((total, invoice) => total + dueOf(invoice), 0),
        notIncurred: notInvoiced + notDone,
        leftInvoice: owing ? (owing.invoiceNumber ?? "") : "",
    };
};

export const toMedicalRecord = (book, { invoices = [], appointments = [] } = {}) => {
    const invoicesByAppointment = new Map();
    for (const invoice of invoices.filter((item) => item.appointmentId != null)) invoicesByAppointment.set(invoice.appointmentId, [...(invoicesByAppointment.get(invoice.appointmentId) ?? []), invoice]);
    // Newest first (day, then time), as the backend sends them
    const visits = list(book.examinations)
        .map((exam) => toVisit(exam, invoicesByAppointment))
        .sort((a, b) => b.sortKey.localeCompare(a.sortKey));
    const plans = list(book.treatmentPlans).map((plan) => toPlan(plan, visits));
    for (const visit of visits) visit.planLink = planLinkOf(visit, plans);
    const upcoming = toUpcoming(appointments);
    for (const plan of plans) addPlanFinance(plan, { invoices, visits, upcoming });
    return {
        clinic: CLINIC,
        patient: { code: book.patientCode ?? "" },
        profile: toProfile(book),
        visits,
        upcoming,
        plans,
        films: list(book.films).map(toFilm),
        chart: [...list(book.chart).map(toChartEntry), ...list(book.toothFindings).map(toFinding)],
        history: toHistory(list(book.history)),
    };
};

export const toDashboardPlans = (book) =>
    list(book.treatmentPlans)
        .filter((plan) => dashboardStatus(plan.status) != null)
        .map((plan) => ({
            treatmentPlanId: plan.id,
            planName: plan.planName ?? MEDICAL_RECORD_TEXT.PLAN,
            status: dashboardStatus(plan.status),
            doctorName: plan.doctorName ?? "",
            proposedAt: plan.createdAt,
            startDate: plan.approvedAt ?? plan.createdAt,
            estimatedTotalCost: toNumber(plan.estimatedTotalCost),
            stages: list(plan.stages).map((stage) => ({
                id: `${plan.id}-${stage.number}`,
                // Real session id, to match AppointmentResponse.planSession.stageId
                stageId: stage.id ?? null,
                stageNumber: stage.number,
                stageName: stage.stageName,
                stageStatus: stage.status,
                scheduledDate: stage.scheduledDate,
                serviceId: stage.serviceId ?? null,
                doctorId: stage.doctorId ?? null,
            })),
        }));
