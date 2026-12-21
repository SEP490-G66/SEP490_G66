import api from "./api";
import { call } from "./receptionService";
import { getMyShifts } from "./myScheduleService";
import { EMPTY_PRESCRIPTION_DRAFT, EMPTY_TREATMENT_DRAFT } from "../utils/data/mockExamination";
import { markEditedCosts, newPlanSession, priceSessions, serviceCost, templateSessions, validatePlan } from "../utils/examination";
import { formatClock, formatNumber, getClinicDateTimeParts, getClinicToday } from "../utils/format";
import { AFTERNOON_STARTS_AT } from "../utils/constants/shift";
import { imagingTypeLabel } from "../utils/imagingRequest";
import { toAddendum } from "../utils/medicalRecord";
import { QUEUE_STATUS } from "../utils/messages";
import { serverNow } from "@/services/clinicTimeService";

// Doctor's examination room ("Khám bệnh"). Every call returns the ApiResponse shape ({ success, message, data, errors }).
// Real API: the room queue (DoctorRoomController), call / skip (QueuesController), start / complete (AppointmentsController),
// step 2 "Khám & Chẩn đoán" (ExaminationsController: content, tooth findings, diagnoses), X-ray orders (ImagingRequestsController)
// and step 3 "Phương án điều trị" (TreatmentPlansController: create / update / propose / approve; types from bookable-services).
// Step 4 "Thực hiện điều trị" works on the plan's stages (start / update / complete) and the visit's follow-up date.
// Step 5 "Kê đơn thuốc" saves the visit's prescription (items, note, finalize / reopen), and step 1 adds the new history
// items to the patient's medical profiles (PatientsController; the backend cannot remove a profile).
//
// A queue item is identified by its appointment id (it does not change when the patient goes for an X-ray and comes back).

const success = (data, message = null) => ({ success: true, message, data, errors: null });
const failure = (message) => ({ success: false, message, data: null, errors: null });

const MESSAGES = [
    [/chosen for a session is not an active doctor/i, "Bác sĩ thực hiện đã chọn cho một buổi không còn hoạt động. Hãy chọn bác sĩ khác."],
    [/Patient is not in the waiting queue|not WAITING|is not waiting/i, "Bệnh nhân không còn trong hàng chờ."],
    [/already has an appointment in service|another .*in service/i, "Đang có bệnh nhân trong phòng. Kết thúc lượt khám trước khi gọi người tiếp theo."],
    [/You already have a patient/i, "Bạn đang có bệnh nhân. Báo vắng mặt hoặc kết thúc lượt khám trước khi gọi người tiếp theo."],
    [/Mark the patient present before starting/i, "Bấm “Có mặt” khi bệnh nhân vào phòng, rồi mới bắt đầu."],
    [/Only a called patient can be marked present/i, "Chỉ báo có mặt được bệnh nhân vừa gọi."],
    [/only mark your own patients/i, "Bạn chỉ thao tác được với bệnh nhân của mình."],
    [/Only a waiting patient can be called|Only WAITING/i, "Bệnh nhân không còn trong hàng chờ."],
    [/This patient is at imaging/i, "Bệnh nhân đang ở phòng chụp chiếu, sẽ quay lại hàng chờ khi có kết quả chụp."],
    [/off duty|not on shift|start your shift/i, "Bạn chưa bắt đầu ca làm. Bấm “Bắt đầu ca” trước khi khám."],
    [/treatment plan of this examination is still a draft/i, "Phương án điều trị còn là bản nháp. Bấm Lưu phương án điều trị, hoặc bỏ hết dịch vụ khỏi phương án, trước khi kết thúc lượt khám."],
    [/can only be changed while you are examining/i, "Chỉ sửa được phương án đã lưu khi đang khám bệnh nhân."],
    [/Only an approved or in-progress treatment plan can be changed with a new version/i, "Phương án đã kết thúc hoặc đã được thay bằng bản mới. Tải lại trang để xem."],
    [/stays in the old version and cannot be changed|already done, in progress, booked or invoiced cannot be removed/i, "Buổi đã làm hoặc đang làm không thay đổi được. Tải lại trang rồi thử lại."],
    [/still has money to collect: its last session cannot be removed/i, "Dịch vụ đã làm hoặc đã lên hoá đơn còn tiền chưa thu nên không xóa được buổi cuối."],
    [/record the symptoms before completing/i, "Ghi nhận triệu chứng của bệnh nhân trước khi kết thúc lượt khám."],
    [/record the symptoms before adding a diagnosis/i, "Ghi nhận triệu chứng của bệnh nhân trước khi thêm chẩn đoán."],
    [/record the condition of the teeth before adding a diagnosis/i, "Ghi nhận tình trạng răng trên sơ đồ trước khi thêm chẩn đoán."],
    [/choose the teeth this diagnosis is about/i, "Chọn ít nhất một răng liên quan cho chẩn đoán."],
    [/Each tooth of a diagnosis must have a recorded condition/i, "Răng liên quan của chẩn đoán phải là răng đã ghi nhận tình trạng."],
    [/This tooth is part of a diagnosis/i, "Răng này đang có trong một chẩn đoán: sửa hoặc xoá chẩn đoán trước."],
    [/at least one diagnosis|clinical notes/i, "Cần ít nhất một chẩn đoán hoặc ghi chú lâm sàng trước khi kết thúc lượt khám."],
    [/draft prescription|finalize the prescription, or delete it/i, "Đơn thuốc nháp còn thuốc: chốt hoặc xoá đơn trước khi kết thúc."],
    [/prescription is finalized/i, "Đơn thuốc đã được chốt. Mở lại đơn để sửa."],
    [/at least one medication before finalizing/i, "Thêm ít nhất một thuốc trước khi chốt đơn."],
    [/medication name is too long|dosage is too long|frequency is too long|duration is too long|instructions are too long/i, "Thông tin thuốc quá dài."],
    [/Please enter the medication name/i, "Nhập tên thuốc."],
    [/Quantity must be a whole number from 1 to 99/i, "Số lượng phải là số nguyên từ 1 đến 99."],
    [/quantity must be/i, "Số lượng phải là số nguyên từ 1 đến 1000."],
    [/prescription note is too long/i, "Lời dặn tối đa 500 ký tự."],
    [/Medication not found in this prescription/i, "Thuốc này không còn trong đơn. Tải lại trang rồi thử lại."],
    [/only IN_SERVICE|must be in service|not in service/i, "Bệnh nhân không còn trong phòng khám (có thể đang đi chụp X-quang)."],
    [/Cannot request imaging because the examination is/i, "Lượt khám đã kết thúc, không gửi chỉ định chụp được."],
    [/Please enter clinical indication/i, "Nhập mục đích chụp."],
    [/Please choose an imaging service/i, "Chọn dịch vụ chụp."],
    [/imaging service is not available/i, "Dịch vụ chụp này đã ngừng, chọn dịch vụ khác."],
    [/Money was already taken for this imaging order/i, "Bệnh nhân đã trả tiền chỉ định chụp này. Hoàn tiền tại quầy trước rồi mới huỷ được."],
    [/A session is done today only during an examination/i, "Chỉ làm buổi điều trị hôm nay trong lượt khám đang diễn ra của bệnh nhân này."],
    [/Only the next session of this service/i, "Mỗi dịch vụ chỉ làm được buổi kế tiếp của dịch vụ đó."],
    [/Please enter target area/i, "Nhập vùng hoặc răng cần chụp."],
    [/Tooth surfaces must be/i, "Mặt răng chỉ gồm M, O, D, B, L."],
    [/tooth condition/i, "Nhập tình trạng răng (tối đa 100 ký tự)."],
    [/tooth number|FDI/i, "Số răng không hợp lệ."],
    [/Too many symptoms/i, "Quá nhiều triệu chứng hoặc triệu chứng quá dài."],
    [/record changed|changed meanwhile|modified by someone/i, "Phiếu khám vừa được thay đổi ở nơi khác. Tải lại trang rồi thử lại."],
    [/Scheduled date is invalid/i, "Ngày dự kiến không hợp lệ: không được ở quá khứ và phải theo thứ tự các buổi."],
    [/at least one treatment stage/i, "Thêm ít nhất một buổi điều trị."],
    [/Estimated cost is invalid/i, "Chi phí dự kiến không hợp lệ."],
    [/service type does not belong to this service or is no longer offered/i, "Loại dịch vụ không thuộc dịch vụ này hoặc đã ngừng áp dụng. Chọn loại khác."],
    [/Only a draft or proposed treatment plan can be edited/i, "Phương án đã được lưu, bấm Sửa phương án để tạo phiên bản mới."],
    [/already has an invoice/i, "Phương án đã có hoá đơn, không sửa được nữa."],
    [/already has an open treatment plan/i, "Lượt khám này đã có phương án điều trị. Tải lại trang để xem."],
    [/not available for booking|Service not found/i, "Có dịch vụ trong phương án không còn hoạt động."],
    [/treatment stage is listed more than once/i, "Một buổi điều trị bị lặp. Tải lại trang rồi thử lại."],
    [/Only a draft treatment plan can be proposed|Only a proposed treatment plan can be approved/i, "Trạng thái phương án vừa thay đổi. Tải lại trang rồi thử lại."],
    [/Enter the price of each procedure that is not in the clinic's list/i, "Nhập đơn giá cho thủ thuật chưa có trong danh mục (nhập 0 nếu không tính tiền)."],
    [/Each procedure needs a name/i, "Thủ thuật chưa hợp lệ: cần tên (tối đa 300 ký tự), đơn vị tính trong danh sách, số lượng từ 1 đến 1.000 và đơn giá không âm."],
    [/treatment result is at most/i, "Kết quả điều trị tối đa 2.000 ký tự."],
    [/no free time left on the follow-up date/i, "Ngày tái khám vừa hết chỗ trống. Chọn ngày khác."],
    [/plan is not approved/i, "Phương án điều trị chưa được lưu. Quay lại bước Phương án điều trị và bấm Lưu phương án điều trị."],
    [/earlier stage is not completed/i, "Còn buổi điều trị trước chưa hoàn thành."],
    [/stage because it is not scheduled|stage because it is not in progress|plan is not in progress/i, "Buổi điều trị này đã kết thúc hoặc chưa bắt đầu. Tải lại trang để xem."],
    [/note when the actual cost differs/i, "Chi phí khác dự kiến: cần có ghi chú cho buổi điều trị."],
    [/Actual cost is invalid/i, "Chi phí thực tế không hợp lệ."],
    [/Follow-up date must be in the future/i, "Ngày tái khám phải sau hôm nay."],
    [/follow-up appointment has already been scheduled/i, "Lượt khám này đã có lịch tái khám."],
    [/time slot is no longer available/i, "Giờ tái khám này vừa có người đặt. Vui lòng chọn giờ khác."],
    [/too far in advance/i, "Ngày tái khám vượt quá thời gian mở lịch."],
    [/No doctor profile is linked/i, "Tài khoản chưa được gắn hồ sơ bác sĩ."],
    // "Kết thúc khám & chuyển tiểu phẫu"
    [/Only the patient you are examining can be referred/i, "Chỉ chuyển tiểu phẫu được bệnh nhân bạn đang khám."],
    // Minor surgery room
    [/Start the minor surgery before/i, "Bấm “Bắt đầu tiểu phẫu” trước khi ghi thủ thuật hoặc hoàn thành."],
    [/Record at least one procedure before finishing/i, "Ghi ít nhất một thủ thuật trước khi hoàn thành tiểu phẫu."],
    [/serve your own patients of the minor surgery room/i, "Bệnh nhân này thuộc hàng chờ tiểu phẫu của bác sĩ khác."],
    [/This visit is no longer in progress/i, "Lượt khám này đã kết thúc. Tải lại trang để xem."],
    [/content of at most 500 characters/i, "Thủ thuật chưa hợp lệ: cần tên (tối đa 300 ký tự), nội dung tối đa 500 ký tự và đơn giá không âm."],
    [/waiting for an X-ray\. Refer/i, "Bệnh nhân đang chờ chụp chiếu. Chuyển phòng sau khi có kết quả chụp."],
    [/You work in the minor surgery room today/i, "Hôm nay bạn trực phòng tiểu phẫu, không cần chuyển bệnh nhân."],
    [/No doctor works in the minor surgery room today/i, "Hôm nay phòng tiểu phẫu không có lịch trực."],
    // "Gia hạn"
    [/Only a visit being examined today can be extended/i, "Chỉ gia hạn được lượt đang khám hôm nay."],
    [/Only a visit with a booked time can be extended/i, "Lượt vãng lai không có giờ hẹn nên không gia hạn được."],
    [/no extension is needed/i, "Lượt khám vẫn kết thúc trong giờ, không cần gia hạn."],
    [/cannot be extended/i, "Không gia hạn được: thời gian thêm vượt ca hoặc đã có lịch khác."],
    [/reason is required to extend/i, "Nhập lý do gia hạn."],
    // Phí khám of a plan session visit
    [/exam fee can be chosen only for a visit booked for a treatment plan session/i, "Chỉ lượt đến làm buổi điều trị theo phương án mới chọn được thu phí khám."],
    [/exam fee can be chosen only while the visit is being examined/i, "Lượt khám đã kết thúc, không đổi được phí khám."],
];

const translate = (response) => {
    if (response.success || !response.message) return response;
    const match = MESSAGES.find(([pattern]) => pattern.test(response.message));
    return match ? { ...response, message: match[1] } : response;
};

// PAUSED (at imaging) is not sent in the doctor's queue
const queueStatusByApi = {
    WAITING: QUEUE_STATUS.WAITING,
    SKIPPED: QUEUE_STATUS.SKIPPED,
    CALLED: QUEUE_STATUS.CALLED,
    ATTENDED: QUEUE_STATUS.ATTENDED,
    IN_PROGRESS: QUEUE_STATUS.IN_EXAMINATION,
};

// Queue of a row: the examination room, or the minor surgery room (patients sent here after their examination)
export const QUEUE_TYPE = { EXAMINATION: "Examination", MINOR_SURGERY: "MinorSurgery" };

// ---- Kept in the browser: the room as last loaded, step reached, drafts of the steps without an API ----

const state = {
    room: new Map(), // appointmentId → API queue item
    snapshot: null,
    local: new Map(), // appointmentId → { history, plan, treatment, prescription }
    saved: new Map(), // examinationId → last saved step 2 draft
    ids: new Map(), // "tooth-123" / "diag-123" (made on screen) → server id
    plans: new Map(), // examinationId → { id, status } of the treatment plan made in this visit
    stageIds: new Map(), // plan session id (made on screen) → treatment stage id
    stageStatus: new Map(), // treatment stage id → StageStatus (Scheduled, InProgress, Completed, Cancelled)
    stageVisits: new Map(), // treatment stage id → appointment id of the visit it is done in ("Thực hiện buổi này hôm nay")
    treatmentSaves: new Map(), // examinationId → the step 4 save on its way (one after another)
    prescriptions: new Map(), // examinationId → the prescription as last saved ({ items with server ids, notes, status })
    prescriptionSaves: new Map(), // examinationId → the step 5 save on its way (one after another)
    planSaves: new Map(), // examinationId → the plan save on its way (saves of one plan run one after another)
    types: new Map(), // serviceId → [{ id, name, price }]: the service's variants ("Loại dịch vụ")
    catalog: [], // [{ serviceId, name }]: the services a doctor can add to a plan (all bookable ones but the check-up)
    catalogFailed: false, // the service list could not be loaded (the picker says so; opening a visit tries again)
    names: new Map(), // serviceId → the service's own name ("Nha khoa tổng quát"), shown under the type's name
    prices: new Map(), // serviceId → price list price of the service itself (used when it has no types)
    templates: new Map(), // serviceId → [{ content, percent }]: the sessions filled in when the service is planned
};

const CLOSED_FOLLOW_UP = ["CANCELLED", "NO_SHOW"];

const liveFollowUp = (followUp) =>
    followUp?.appointmentId && !CLOSED_FOLLOW_UP.includes(followUp.status)
        ? { date: followUp.appointmentDate, slotStart: followUp.timeSlotStart, slotEnd: followUp.timeSlotEnd, doctorName: followUp.doctorName ?? "", status: followUp.status }
        : null;

const stepKey = (examinationId) => `oze.exam.step.${examinationId}`;
const readStep = (examinationId) => {
    try {
        return Number(localStorage.getItem(stepKey(examinationId))) || 0;
    } catch {
        return 0;
    }
};
const writeStep = (examinationId, step) => {
    try {
        localStorage.setItem(stepKey(examinationId), String(step));
    } catch {
        // private window: the step is only lost on reload
    }
};
const clearStep = (examinationId) => {
    try {
        localStorage.removeItem(stepKey(examinationId));
    } catch {
        // nothing to clear
    }
};

const ageOf = (birthDate) => {
    if (!birthDate) return null;
    const [year, month, day] = birthDate.split("-").map(Number);
    const [nowYear, nowMonth, nowDay] = getClinicToday().split("-").map(Number);
    return nowYear - year - (nowMonth < month || (nowMonth === month && nowDay < day) ? 1 : 0);
};

const shortDate = (value) => (value ? getClinicDateTimeParts(value).date : "");

// The general check-up is the visit itself, so it gets no treatment plan line.
const isCheckup = (service) => /khám tổng quát/i.test(service.name ?? "");

// Price list cost of a planned service (its type's price × quantity, or the service's own price when it has no types)
const priceOf = (service) => serviceCost(service, typesOf(service.serviceId), state.prices.get(service.serviceId));

// A booked service with one first session. The type the patient chose ("Trám răng" of "Nha khoa tổng quát") is the
// type of the whole service and is not changed; the session costs the price list price.
const planFromServices = (item, doctorName) => ({
    code: `KH${String(item.appointmentId).padStart(6, "0")}`,
    doctorName,
    services: item.services
        .filter((service) => !isCheckup(service))
        .map((service, index) => {
            const typeId = service.variantId ? String(service.variantId) : "";
            const planned = {
                id: `plan-${service.serviceId}-${index}`,
                serviceId: service.serviceId,
                name: service.name,
                status: "notStarted",
                typeId,
                typeLocked: Boolean(typeId),
                quantity: 1,
                sessions: [{ ...newPlanSession(`session-${service.serviceId}-${index}-1`), typeId }],
            };
            const filled = withTemplate(planned);
            return priceSessions(filled, priceOf(filled));
        }),
});

const localOf = (item, doctorName = "") => {
    if (!state.local.has(item.appointmentId)) {
        state.local.set(item.appointmentId, {
            history: { allergies: [], conditions: [], dental: [] },
            plan: planFromServices(item, doctorName),
            treatment: structuredClone(EMPTY_TREATMENT_DRAFT),
            prescription: structuredClone(EMPTY_PRESCRIPTION_DRAFT),
        });
    }
    return state.local.get(item.appointmentId);
};

// ---- Step 3 treatment plan: the screen's services → sessions, the backend's flat list of stages ----
// A session is one stage: title = StageName, date = ScheduledDate, cost = EstimatedCost (worked out by the backend from the
// price list), typeId = ServiceVariantId, the service's quantity = Quantity, note = Description. Stages saved before the
// variant column existed kept the type on the first line of their Description ("Loại: ..."): still read as a fallback.

const TYPE_LINE = "Loại: ";
const PLAN_OPEN_STATUSES = ["Draft", "Proposed", "Approved", "InProgress"];
const PLAN_EDITABLE_STATUSES = ["Draft", "Proposed"];
// An agreed plan is changed with a new version (POST treatmentplans/{id}/versions)
const PLAN_AGREED_STATUSES = ["Approved", "InProgress"];
// The patient did not agree to the plan made in this visit; it stays on the visit, read-only
const PLAN_REJECTED = "Rejected";
// Every session done: shown read-only, no new plan is suggested in its place
const PLAN_COMPLETED = "Completed";
const STAGE_OPEN_STATUSES = ["Scheduled", "InProgress"];

// The variants of every bookable service (GET api/appointments/bookable-services) and the services the doctor can add
// to a plan: what the examination finds may need a service the patient did not book. Loaded again each time a visit is
// opened, so a price the manager changed shows in the next visit without reloading the page (a saved plan keeps the
// cost it was quoted at); when the list cannot be loaded the one loaded before stays.
const loadPlanTypes = async () => {
    const response = await call(() => api.get("/api/appointments/bookable-services"));
    state.catalogFailed = !response.success && state.types.size === 0;
    if (!response.success) return;
    state.types.clear();
    state.names.clear();
    state.prices.clear();
    state.templates.clear();
    state.catalog.length = 0;
    for (const service of response.data ?? []) {
        state.names.set(service.serviceId, service.serviceName);
        state.types.set(
            service.serviceId,
            (service.variants ?? []).map((variant) => ({
                id: String(variant.variantId),
                name: variant.variantName,
                price: Number(variant.referencePrice) || 0,
            })),
        );
        state.prices.set(service.serviceId, Number(service.referencePrice) || 0);
        // The amounts are kept as the sessions' weights ("percent"): split by priceSessions over the cost of the line,
        // so a template set for one item gives the same amounts when the quantity is 1. A type's template is kept as
        // "serviceId:typeId" (a service with several types sets its sessions on each type).
        const weights = (template) => (template ?? []).map((session) => ({ content: session.content, percent: Number(session.amount) || 0 }));
        state.templates.set(service.serviceId, weights(service.sessionTemplate));
        for (const variant of service.variants ?? []) state.templates.set(`${service.serviceId}:${variant.variantId}`, weights(variant.sessionTemplate));
        if (!service.isMandatory && !isCheckup({ name: service.serviceName })) state.catalog.push({ serviceId: service.serviceId, name: service.serviceName });
    }
};

const typesOf = (serviceId) => state.types.get(serviceId) ?? [];
// The template of the service's type if it has one, else the service's own
const templateOf = (service) => (service.typeId && state.templates.get(`${service.serviceId}:${service.typeId}`)?.length ? state.templates.get(`${service.serviceId}:${service.typeId}`) : state.templates.get(service.serviceId) ?? []);

// A service still with only the empty first session it was suggested with: filled in from its template, if it has one
const withTemplate = (service) => {
    const template = templateOf(service);
    const [only, ...rest] = service.sessions;
    const untouched = only && !rest.length && only.cost == null && !only.title.trim() && !only.note.trim() && !only.date;
    return template.length && untouched ? { ...service, sessions: templateSessions(template, only.id, service.typeId) } : service;
};

const readDescription = (serviceId, description) => {
    const [first = "", ...rest] = String(description ?? "").split("\n");
    if (!first.startsWith(TYPE_LINE)) return { typeId: "", note: description ?? "" };
    const name = first.slice(TYPE_LINE.length);
    return { typeId: typesOf(serviceId).find((option) => option.name === name)?.id ?? "", note: rest.join("\n") };
};

const serviceStatusOf = (sessions, stages) => {
    if (sessions.length && sessions.every((session) => session.status === "done")) return "done";
    return sessions.some((session) => session.status === "done") || stages.some((stage) => stage.stageStatus === "InProgress") ? "inProgress" : "notStarted";
};

// Written by the backend on a session the patient did not agree to (TreatmentPlanConstants.DeclinedByPatientNote)
const DECLINED_NOTE = "Bệnh nhân không đồng ý làm dịch vụ này";

// The backend's plan as the screen shows it: one planned service per run of stages of the same service and type, in stage
// order (the same service and type planned twice in a row reads as one line: a stage has no other field to tell them
// apart). The services the patient booked but the doctor left out of the saved plan are not added back.
const planFromApi = (plan, item, doctorName) => {
    const base = planFromServices(item, doctorName);
    const services = [];
    const stagesOf = new Map();
    // A session the patient refused when the plan was saved is not part of the plan shown (the record keeps it)
    const stages = plan.stages.filter((stage) => !(stage.stageStatus === "Cancelled" && stage.notes === DECLINED_NOTE));
    // Services already started in an earlier version of the plan (their done sessions stay there)
    const startedBefore = new Set((plan.startedInOtherVersions ?? []).map((entry) => `${entry.serviceId}:${entry.serviceVariantId ?? ""}`));
    for (const stage of [...stages].sort((a, b) => a.stageNumber - b.stageNumber)) {
        const described = readDescription(stage.serviceId, stage.description);
        const booked = base.services.find((entry) => entry.serviceId === stage.serviceId);
        // The stage's variant; an old stage: the type line of its description; no type saved yet: the type the patient booked
        const typeId = (stage.serviceVariantId ? String(stage.serviceVariantId) : "") || described.typeId || booked?.typeId || "";
        // A new line when the service or the type changes from the stage before
        const last = services[services.length - 1];
        let service = last && last.serviceId === stage.serviceId && last.typeId === typeId ? last : null;
        if (!service) {
            // added: the doctor put it in the plan, the patient did not book it (it can be taken out again)
            const isBooked = Boolean(booked) && (!booked.typeLocked || booked.typeId === typeId) && !services.some((entry) => entry.serviceId === stage.serviceId);
            service = {
                id: `plan-stage-${stage.id}`,
                serviceId: stage.serviceId,
                name: stage.serviceName ?? "",
                typeId,
                typeLocked: isBooked && booked.typeLocked,
                quantity: stage.quantity ?? 1,
                sessions: [],
                // Started in an earlier version: its last session still to do carries the money left, it is not removed
                startedBefore: startedBefore.has(`${stage.serviceId}:${stage.serviceVariantId ?? ""}`),
                ...(!isBooked && { added: true }),
            };
            services.push(service);
            stagesOf.set(service.id, []);
        }
        const sessionId = `stage-${stage.id}`;
        state.stageIds.set(sessionId, stage.id);
        state.stageStatus.set(stage.id, stage.stageStatus);
        state.stageVisits.set(stage.id, stage.appointmentId ?? null);
        stagesOf.get(service.id).push(stage);
        service.sessions.push({
            id: sessionId,
            title: stage.stageName ?? "",
            ...described,
            typeId,
            date: stage.scheduledDate ?? "",
            duration: stage.durationMinutes ? String(stage.durationMinutes) : "",
            cost: stage.estimatedCost == null ? null : Number(stage.estimatedCost),
            status: stage.stageStatus === "Completed" ? "done" : "pending",
            // The day the session was done ("yyyy-mm-dd"), once done
            actualDate: stage.actualDate ?? "",
            // Its payment: "Paid" once its invoice is paid; null or "Owing" otherwise
            payment: stage.paymentStatus ?? null,
            amountPaid: Number(stage.amountPaid) || 0,
            // Done or cancelled (stays in the old version) or being done (moves as it is): not changed in a new version
            lockReason:
                stage.stageStatus === "Completed"
                    ? "Đã làm"
                    : stage.stageStatus === "InProgress"
                      ? "Đang làm"
                      : stage.stageStatus === "Cancelled"
                        ? "Đã huỷ"
                        : // Billed (a deposit taken before it is done): kept as it is, and its service stays in the plan
                          stage.invoiced
                          ? "Đã lên hoá đơn"
                          : null,
            // "" = the planning doctor; a session given to another doctor keeps that doctor's id
            doctorId: stage.assignedDoctorId && stage.assignedDoctorId !== plan.createdByDoctorId ? String(stage.assignedDoctorId) : "",
        });
    }
    // An agreed plan keeps the money agreed: each service costs what its sessions in this version cost (a new version holds
    // only the sessions still to do, at the price agreed then), not the price list's price now. Its type changed: the price list.
    const agreed = plan.status === "Approved" || plan.status === "InProgress";
    for (const [index, service] of services.entries()) {
        service.status = serviceStatusOf(service.sessions, stagesOf.get(service.id));
        if (agreed) {
            service.agreedPrice = stagesOf
                .get(service.id)
                .filter((stage) => stage.stageStatus !== "Cancelled")
                .reduce((total, stage) => total + (Number(stage.estimatedCost) || 0), 0);
            service.agreedTypeId = service.typeId;
        }
        services[index] = markEditedCosts(service);
    }
    return {
        code: `KH${String(plan.treatmentPlanId).padStart(6, "0")}`,
        doctorName: plan.createdByDoctorName ?? doctorName,
        planId: plan.treatmentPlanId,
        status: plan.status,
        ...(plan.status === PLAN_REJECTED && { rejectReason: plan.cancellationReason ?? "" }),
        services,
    };
};

// The plan made in this visit (ExaminationDetailResponse lists the plans of the examination), or null
const loadPlan = async (examinationId) => {
    const visit = await call(() => api.get(`/api/medical-records/examinations/${examinationId}`));
    const plans = visit.success ? (visit.data?.treatmentPlans ?? []) : [];
    // The plan being worked on, else the one finished in this visit (its last session done here), else a rejected one
    const summary =
        plans.find((plan) => PLAN_OPEN_STATUSES.includes(plan.status)) ??
        plans.find((plan) => plan.status === PLAN_COMPLETED) ??
        plans.find((plan) => plan.status === PLAN_REJECTED);
    if (!summary) return null;
    const detail = await call(() => api.get(`/api/treatmentplans/${summary.id}`));
    if (!detail.success) return null;
    state.plans.set(examinationId, { id: detail.data.treatmentPlanId, status: detail.data.status });
    return detail.data;
};

// ---- Workspace (queue panel) ----

const shiftOf = (shifts) => {
    const now = formatClock(serverNow());
    const shift =
        shifts.find((s) => s.actualStartTime && !s.actualEndTime) ??
        shifts.find((s) => now < String(s.shiftEnd ?? "").slice(0, 5)) ??
        shifts[shifts.length - 1];
    if (!shift) return { name: "Hôm nay", start: "", end: "", roomName: null };
    const start = String(shift.shiftStart ?? "").slice(0, 5);
    return { name: start < AFTERNOON_STARTS_AT ? "Ca sáng" : "Ca chiều", start, end: String(shift.shiftEnd ?? "").slice(0, 5), roomName: shift.roomName ?? null };
};

// A waiting patient back with the films (a patient still at imaging is in atImaging)
const imagingBadge = (item) => (item.imagingStage === "DONE" && !item.note ? "IMAGING_DONE" : undefined);

const toQueueItem = (item) => {
    const status = queueStatusByApi[item.status] ?? QUEUE_STATUS.WAITING;
    // A visit handed over from another room (item.note "Chuyển từ…") is resumed too, but it is not back from an X-ray
    const surgery = item.queueType === QUEUE_TYPE.MINOR_SURGERY;
    const badge = status === QUEUE_STATUS.WAITING && !surgery ? imagingBadge(item) : undefined;
    return {
        id: item.appointmentId,
        queueEntryId: item.queueEntryId,
        queueType: item.queueType ?? QUEUE_TYPE.EXAMINATION,
        surgery,
        // Minor surgery: the procedures recorded so far ({ id, procedureId, name, description, unitPrice, createdAt })
        procedures: (item.procedures ?? []).map((procedure) => ({ ...procedure, unit: "", quantity: 1, description: procedure.description ?? "" })),
        queueNumber: item.queueNumber,
        patientName: item.patientName,
        calledAheadOf: item.calledAheadOf ?? null,
        status,
        badge,
        step: status === QUEUE_STATUS.IN_EXAMINATION && item.examinationId && !surgery ? readStep(item.examinationId) : undefined,
        startedAt: item.startedAt ? Date.parse(item.startedAt) : undefined,
        // Examination time: seconds counted so far (imaging left out) and since when it runs (undefined while paused)
        elapsedSeconds: item.elapsedSeconds ?? 0,
        runningSince: item.runningSince ? Date.parse(item.runningSince) : undefined,
        // Back from the X-ray with the examination open: "Tiếp tục khám" goes on from where it paused
        returning: Boolean(item.isReturning),
        // Booked time of the visit; the end moves when the doctor extends it (walk-ins have none)
        slotStart: item.timeSlotStart ? item.timeSlotStart.slice(0, 5) : null,
        slotEnd: item.timeSlotEnd ? item.timeSlotEnd.slice(0, 5) : null,
        // Shown on the doctor's "Hàng chờ" page
        patientId: item.patientId,
        patientCode: item.patientCode ?? "",
        services: (item.services ?? []).map((service) => service.name),
        priority: item.priority > 0,
        // 1 Ưu tiên, 2 Khẩn cấp, set at check-in or by the receptionist, and why
        priorityLevel: item.priority ?? 0,
        priorityReason: item.priorityReason ?? "",
        skipCount: item.skipCount ?? 0,
        // "Chuyển từ Phòng khám · BS. Lê Thu Hà · Nhổ răng 38" when referred from another room
        note: item.note ?? "",
    };
};

const loadWorkspace = async () => {
    const today = getClinicToday();
    const [roomResponse, shiftResponse] = await Promise.all([
        call(() => api.get("/api/doctor-room")),
        getMyShifts({ fromDate: today, toDate: today }),
    ]);
    if (!roomResponse.success) return translate(roomResponse);

    const room = roomResponse.data ?? { queue: [], done: [] };
    state.room = new Map(room.queue.map((item) => [item.appointmentId, item]));
    const shifts = shiftResponse.success ? (Array.isArray(shiftResponse.data) ? shiftResponse.data : (shiftResponse.data?.items ?? [])) : [];
    state.snapshot = {
        shift: shiftOf(shifts.filter((s) => String(s.workDate ?? today).slice(0, 10) === today)),
        queue: room.queue.map(toQueueItem),
        // Sent to imaging and not back yet: listed after the queue on the "Hàng chờ" page
        atImaging: (room.atImaging ?? []).map((item) => ({ ...toQueueItem(item), status: QUEUE_STATUS.PAUSED, badge: "AT_IMAGING" })),
        done: [...room.done].reverse().map((item) => ({
            id: item.appointmentId,
            surgery: item.queueType === QUEUE_TYPE.MINOR_SURGERY,
            queueNumber: item.queueNumber,
            patientName: item.patientName,
            finishedAt: formatClock(item.completedAt),
            calledAheadOf: item.calledAheadOf ?? null,
        })),
    };
    return success(state.snapshot);
};

// Runs a queue action, then reloads the room so the page shows the new queue.
const thenReload = async (request, message) => {
    const response = translate(await call(request));
    if (!response.success) return response;
    const reloaded = await loadWorkspace();
    return reloaded.success ? success(reloaded.data, message) : reloaded;
};

const itemOf = (id) => state.room.get(id);

// The examination of a queue item once it has started (null before): other services call its examination's endpoints.
export const examinationIdOf = (id) => itemOf(id)?.examinationId ?? null;

// Queue of the doctor's room for the current shift: { shift, queue, done }.
export const getExamWorkspace = () => loadWorkspace();

const roomOf = (item) => (item.queueType === QUEUE_TYPE.MINOR_SURGERY ? "phòng tiểu phẫu" : "phòng khám");

// "Gọi": a waiting patient, or one skipped earlier (at the end of the queue). With others waiting ahead, the API answers
// code QUEUE_ERROR_CODE.CALL_OUT_OF_ORDER; once the doctor confirms, the call is sent again with force.
export const callPatient = async (id, { force = false } = {}) => {
    const item = itemOf(id);
    if (!item || (item.status !== "WAITING" && item.status !== "SKIPPED")) return failure("Bệnh nhân không còn trong hàng chờ.");
    return thenReload(
        () => api.post(`/api/queues/${item.queueEntryId}/call`, null, { params: force ? { force: true } : undefined }),
        `Đã gọi số ${item.queueNumber} · ${item.patientName} vào ${roomOf(item)}.`,
    );
};

// "Có mặt": the called patient is in the room (then "Bắt đầu")
export const attendPatient = async (id) => {
    const item = itemOf(id);
    if (!item || item.status !== "CALLED") return failure("Chỉ báo có mặt được bệnh nhân vừa gọi.");
    return thenReload(() => api.post(`/api/queues/${item.queueEntryId}/attend`), `Số ${item.queueNumber} · ${item.patientName} đã có mặt.`);
};

// "Vắng mặt": the patient is SKIPPED, to the end of the queue. Missed more often than the clinic allows, a patient not
// examined yet is closed as "Không đến" (the API says so in its message).
export const markAbsent = async (id) => {
    const item = itemOf(id);
    if (!item || item.status !== "CALLED") return failure("Chỉ báo vắng mặt được bệnh nhân đã gọi.");
    const response = translate(await call(() => api.post(`/api/queues/${item.queueEntryId}/skip`)));
    if (!response.success) return response;
    const message =
        response.data?.status === "NO_SHOW"
            ? `Số ${item.queueNumber} · ${item.patientName} vắng mặt quá số lần cho phép, lượt khám chuyển sang Không đến.`
            : `Đã chuyển số ${item.queueNumber} · ${item.patientName} xuống cuối hàng chờ.`;
    const reloaded = await loadWorkspace();
    return reloaded.success ? success(reloaded.data, message) : reloaded;
};

// "Bắt đầu khám": only the patient marked present ("Có mặt")
export const startExamination = async (id) => {
    const item = itemOf(id);
    if (!item) return failure("Bệnh nhân không còn trong hàng chờ.");
    if (item.status !== "ATTENDED" && item.status !== "IN_PROGRESS") return failure("Bấm “Có mặt” khi bệnh nhân vào phòng, rồi mới bắt đầu.");
    const response = translate(await call(() => api.post(`/api/appointments/${id}/start-examination`)));
    if (!response.success) return response;
    // A new examination starts at step 1; one resumed after an X-ray keeps the step it had reached
    if (!item.examinationId) writeStep(response.data.examinationId, 0);
    const reloaded = await loadWorkspace();
    return reloaded.success ? success(reloaded.data, `${item.examinationId ? "Tiếp tục khám" : "Bắt đầu khám"} ${item.patientName}.`) : reloaded;
};

// "Kết thúc khám & chuyển tiểu phẫu": the examination ends here as with "Kết thúc lượt khám" (same checks), and the patient
// waits in the minor surgery room's queue. The visit stays open until the surgery is done; it is paid once after that.
export const referToMinorSurgery = async (id, { note }) => {
    const item = itemOf(id);
    if (!item || item.status !== "IN_PROGRESS") return failure("Chỉ chuyển tiểu phẫu được bệnh nhân đang khám.");
    const response = await thenReload(
        () => api.post(`/api/appointments/${id}/refer-minor-surgery`, { note: note?.trim() || null }),
        `Đã kết thúc khám và chuyển ${item.patientName} sang phòng tiểu phẫu.`,
    );
    if (response.success && item.examinationId) forgetExamination(id, item.examinationId);
    return response;
};

// ---- Minor surgery room (the surgery doctor; the queue entry is the row's queueEntryId) ----

const surgeryItemOf = (id) => {
    const item = itemOf(id);
    return item?.queueType === QUEUE_TYPE.MINOR_SURGERY ? item : null;
};

// "Bắt đầu tiểu phẫu": the patient marked present is taken in
export const startMinorSurgery = async (id) => {
    const item = surgeryItemOf(id);
    if (!item || item.status !== "ATTENDED") return failure("Bấm “Có mặt” khi bệnh nhân vào phòng, rồi mới bắt đầu.");
    return thenReload(() => api.post(`/api/minor-surgeries/${item.queueEntryId}/start`), `Bắt đầu tiểu phẫu ${item.patientName}.`);
};

// Saves the whole list of procedures of the surgery in progress (same fields as a treatment session's procedure)
export const saveMinorSurgeryProcedures = async (id, procedures) => {
    const item = surgeryItemOf(id);
    if (!item || item.status !== "IN_PROGRESS") return failure("Bấm “Bắt đầu tiểu phẫu” trước khi ghi thủ thuật hoặc hoàn thành.");
    const body = {
        procedures: procedures.map((procedure) => ({
            procedureId: procedure.procedureId ?? null,
            name: procedure.name,
            description: procedure.description?.trim() || null,
            quantity: 1,
            unitPrice: procedure.unitPrice ?? null,
        })),
    };
    return thenReload(() => api.put(`/api/minor-surgeries/${item.queueEntryId}/procedures`, body), "Đã lưu thủ thuật.");
};

// "Hoàn thành tiểu phẫu": the procedures go on the visit's invoice and the visit is done (paid at the desk)
export const completeMinorSurgery = async (id) => {
    const item = surgeryItemOf(id);
    if (!item || item.status !== "IN_PROGRESS") return failure("Bấm “Bắt đầu tiểu phẫu” trước khi ghi thủ thuật hoặc hoàn thành.");
    return thenReload(
        () => api.post(`/api/minor-surgeries/${item.queueEntryId}/complete`),
        `Đã hoàn thành tiểu phẫu của ${item.patientName}. Bệnh nhân ra quầy lễ tân thanh toán.`,
    );
};

// "Gia hạn": what holding the doctor longer would take ({ needed, newEnd, withinShift, conflictStart, canExtend, ... })
export const checkExtension = async (id, extraMinutes) =>
    translate(await call(() => api.get(`/api/appointments/${id}/extension`, { params: { extraMinutes } })));

// "Gia hạn": saves the new end of the visit, then reloads the room
// A visit for a plan session: whether its exam fee is collected ({ success, data: AppointmentResponse })
export const setSessionExamFee = async (appointmentId, charge) =>
    translate(await call(() => api.put(`/api/appointments/${appointmentId}/exam-fee`, { charge })));

export const extendVisit = async (id, { extraMinutes, reason }) =>
    thenReload(() => api.post(`/api/appointments/${id}/extend`, { extraMinutes, reason }), "Đã gia hạn lượt khám.");

export const endExamination = async (id) => {
    const item = itemOf(id);
    if (!item) return failure("Lượt khám này không còn mở.");
    const response = await thenReload(() => api.post(`/api/appointments/${id}/complete-examination`), `Đã kết thúc lượt khám của ${item.patientName}.`);
    if (response.success && item.examinationId) forgetExamination(id, item.examinationId);
    return response;
};

// The examination is over: what the browser kept for it goes
function forgetExamination(id, examinationId) {
    clearStep(examinationId);
    state.saved.delete(examinationId);
    state.plans.delete(examinationId);
    state.planSaves.delete(examinationId);
    state.treatmentSaves.delete(examinationId);
    state.prescriptions.delete(examinationId);
    state.prescriptionSaves.delete(examinationId);
    state.local.delete(id);
}

// ---- The record shown for one patient ----

const toEntry = (finding) => ({
    id: finding.id,
    tooth: Number(finding.toothNumber),
    condition: finding.condition,
    surfaces: finding.surfaces ?? [],
    note: finding.notes ?? "",
    ...(finding.isReplaced ? { replaced: true } : {}),
});


const toDiagnosis = (diagnosis) => ({ id: diagnosis.id, code: diagnosis.diagnosisCode ?? "", name: diagnosis.diagnosisName ?? "", teeth: diagnosis.teeth ?? [], note: diagnosis.description ?? "" });

const FILM_STATUS = { Pending: "requested", InProgress: "requested", Completed: "captured", Cancelled: "cancelled" };

const toFilm = (request, review) => ({
    id: request.id,
    code: `IR-${request.id}`,
    type: imagingTypeLabel(request.imagingType),
    area: request.targetArea ?? "",
    purpose: request.clinicalIndication ?? "",
    status:
        review?.status === "Approved" ? "reviewed" : review?.status === "Retake" ? "retake" : (FILM_STATUS[request.requestStatus] ?? "requested"),
    sentAt: formatClock(request.createdAt),
});

const loadFilms = async (examinationId) => {
    const [requests, reviews] = await Promise.all([
        call(() => api.get(`/api/examinations/${examinationId}/imaging-requests`)),
        call(() => api.get("/api/imaging-reviews")),
    ]);
    const reviewById = new Map((reviews.success ? reviews.data : []).map((review) => [review.id, review]));
    return (requests.success ? requests.data : []).slice().reverse().map((request) => toFilm(request, reviewById.get(request.id)));
};

// Step 1 history groups ↔ the patient's medical profiles (PatientMedicalProfiles.RecordType). Dental history has no
// record type of its own: it is a "History" profile marked by this description.
const DENTAL_HISTORY_MARK = "Tiền sử nha khoa";
const HISTORY_GROUPS = [
    { key: "allergies", recordType: "Allergy", description: null },
    { key: "conditions", recordType: "Condition", description: null },
    { key: "dental", recordType: "History", description: DENTAL_HISTORY_MARK },
];

const sameTitle = (a, b) => a.trim().toLowerCase() === b.trim().toLowerCase();

export const historyFromProfiles = (profiles) => {
    const titles = (match) => [...new Set(profiles.filter(match).map((profile) => profile.title?.trim()).filter(Boolean))];
    const isDental = (profile) => profile.recordType === "History" && profile.description === DENTAL_HISTORY_MARK;
    return {
        allergies: titles((profile) => profile.recordType === "Allergy"),
        // Other history (not dental) is shown with the underlying conditions, as before
        conditions: titles((profile) => profile.recordType === "Condition" || (profile.recordType === "History" && !isDental(profile))),
        dental: titles(isDental),
    };
};

const loadHistoryAndVisits = async (item) => {
    const response = await call(() => api.get(`/api/medical-records/patients/${item.patientId}`));
    if (!response.success) return { history: null, visits: [] };
    const profiles = response.data.medicalProfiles ?? [];
    return {
        history: historyFromProfiles(profiles),
        visits: (response.data.examinations ?? [])
            .filter((visit) => visit.id !== item.examinationId)
            .map((visit) => ({
                id: visit.id,
                date: visit.appointmentDate ? visit.appointmentDate.split("-").reverse().join("/") : "",
                doctor: visit.doctorName ?? "",
                summary: [visit.primaryDiagnosis, visit.chiefComplaint].filter(Boolean).join(" · "),
                addenda: (visit.addenda ?? []).map(toAddendum),
            })),
    };
};

// "Ê buốt khi ăn nóng / lạnh, Đau khi nhai. Ê buốt răng hàm dưới trái…": the ticked symptoms of an older visit, then its notes
const symptomsText = (symptoms, notes) => {
    const ticked = (symptoms ?? []).filter(Boolean).join(", ");
    const text = (notes ?? "").trim();
    if (!ticked) return text;
    return text ? `${ticked}. ${text}` : ticked;
};

// Everything the exam screen shows about one patient in the queue, including the step 2 draft (record.exam).
// A visit booked for a plan session: its exam fee (the first booked service), collected only when the doctor ticks it.
// Null for any other visit (which always pays its exam fee) or an exam booked at 0 ₫.
const sessionExamFeeOf = (appointment) => {
    const data = appointment?.success ? appointment.data : null;
    if (!data?.planSession) return null;
    const exam = (data.services ?? []).find((service) => service.serviceId === data.serviceId);
    const amount = Number(exam?.priceAtBooking) || 0;
    return amount > 0 ? { appointmentId: data.id, amount, charge: Boolean(data.chargeExamFee) } : null;
};

export const getExamRecord = async (id) => {
    const item = itemOf(id);
    if (!item) return failure("Không tìm thấy hồ sơ của bệnh nhân này.");

    const [work, films, past, visitPlan, , appointment] = await Promise.all([
        item.examinationId ? call(() => api.get(`/api/examinations/${item.examinationId}`)) : Promise.resolve(null),
        item.examinationId ? loadFilms(item.examinationId) : Promise.resolve([]),
        loadHistoryAndVisits(item),
        item.examinationId ? loadPlan(item.examinationId) : Promise.resolve(null),
        loadPlanTypes(),
        call(() => api.get(`/api/appointments/${item.appointmentId}`)),
    ]);
    if (work && !work.success) return translate(work);

    // A later visit (a session of a plan made in an earlier visit): the plan being carried out
    let savedPlan = visitPlan;
    const sessionPlanId = appointment?.success ? appointment.data?.planSession?.treatmentPlanId : null;
    if (!savedPlan && sessionPlanId && item.examinationId) {
        const detail = await call(() => api.get(`/api/treatmentplans/${sessionPlanId}`));
        if (detail.success && PLAN_OPEN_STATUSES.includes(detail.data.status)) {
            savedPlan = detail.data;
            state.plans.set(item.examinationId, { id: detail.data.treatmentPlanId, status: detail.data.status });
        }
    }

    const local = localOf(item);
    // The plan saved in this visit; until there is one, the draft made from the registered services
    if (savedPlan) local.plan = planFromApi(savedPlan, item, local.plan.doctorName);
    // The draft may have been made before the prices and templates were in: a service not touched yet is filled in from
    // its template, and the costs not set yet are split from the price list now
    else
        local.plan.services = local.plan.services.map((service) => {
            const filled = withTemplate(service);
            return filled.sessions.every((session) => session.cost == null) || filled !== service ? priceSessions(filled, priceOf(filled)) : filled;
        });
    // Every service can be added to the plan, so the types and prices of all of them
    const planTypes = Object.fromEntries(state.types);
    const planPrices = Object.fromEntries(state.prices);
    if (past.history) {
        // What the patient's record already has: shown ticked and locked (the backend can add a profile, not remove one)
        local.historySaved = past.history;
        if (!local.historyLoaded) {
            local.history = structuredClone(past.history);
            local.historyLoaded = true;
        }
    }

    const data = work?.data;
    // Step 4 after a reload: the session still in progress comes back from its stage (what was done, the note), and the
    // follow-up date from the examination. Once per visit, so a draft being edited is not replaced.
    if (!local.treatmentLoaded && (savedPlan || data)) {
        const running = savedPlan?.stages.find((stage) => stage.stageStatus === "InProgress");
        if (running) local.treatment = { ...local.treatment, ...treatmentFromStage(running), sessionId: `stage-${running.id}` };
        if (data?.followUpDate && !local.treatment.followUp) local.treatment = { ...local.treatment, followUp: { date: data.followUpDate } };
        local.treatmentLoaded = true;
    }
    // Step 5: the prescription of the visit as the backend has it (an empty draft until a medicine is added)
    if (data?.prescription) {
        local.prescription = toPrescription(data.prescription);
        state.prescriptions.set(item.examinationId, structuredClone(local.prescription));
    }
    // The reason for the visit starts from what the patient said when booking / checking in
    const exam = data
        ? {
              chiefComplaint: data.chiefComplaint ?? item.reason ?? "",
              // Symptoms are one free text now (clinicalNotes); a visit saved with ticked symptoms shows them first
              symptoms: [],
              note: symptomsText(data.symptoms, data.clinicalNotes),
              entries: (data.toothFindings ?? []).map(toEntry),
              films,
              diagnoses: (data.diagnoses ?? []).map(toDiagnosis),
          }
        : { chiefComplaint: item.reason ?? "", symptoms: [], note: "", entries: [], films, diagnoses: [] };
    if (data) state.saved.set(item.examinationId, { ...structuredClone(exam), chiefComplaint: data.chiefComplaint ?? "" });

    return success(
        structuredClone({
            encounterCode: item.appointmentCode,
            patient: {
                code: item.patientCode,
                name: item.patientName,
                gender: item.gender ? String(item.gender).toLowerCase() : null,
                birthdate: item.dateOfBirth ?? "",
                age: ageOf(item.dateOfBirth),
                phone: item.phoneNumber ?? "",
                emergencyPhone: item.emergencyContactPhone ?? "",
                address: item.address ?? "",
            },
            services: item.services.map((service) => ({ id: service.serviceId, name: service.name })),
            intake: {
                reason: item.reason ?? "",
                checkInAt: item.checkInAt ? formatClock(item.checkInAt) : "",
                appointmentTime: item.timeSlotStart ? item.timeSlotStart.slice(0, 5) : null,
            },
            history: local.history,
            historySaved: local.historySaved ?? { allergies: [], conditions: [], dental: [] },
            visits: past.visits,
            exam,
            // A visit to do a session of a plan: the symptoms were taken when the plan was made
            planSessionVisit: Boolean(data?.isPlanSessionVisit),
            plan: local.plan,
            planTypes,
            planPrices,
            planTemplates: Object.fromEntries(state.templates),
            planCatalog: state.catalog,
            planCatalogFailed: state.catalogFailed,
            planNames: Object.fromEntries(state.names),
            treatment: local.treatment,
            prescription: local.prescription,
            doctor: appointment?.success ? { id: appointment.data?.doctorId ?? null, name: appointment.data?.doctorName ?? "" } : { id: null, name: "" },
            followUp: liveFollowUp(data?.followUp),
            examFee: sessionExamFeeOf(appointment),
        }),
    );
};

// Plan status (API) -> MEDICAL_RECORD_PLAN_STATUS key; a draft was never proposed and is not shown
const VISIT_PLAN_STATUS = { Proposed: "proposed", Approved: "active", InProgress: "active", Completed: "done", Cancelled: "stopped", Superseded: "superseded", Rejected: "rejected" };

// "Hàn răng (Hàn r37) — 320.000 ₫"; a procedure of the plan has no price of its own ("Cấy trụ Implant (r36)")
const procedureText = (procedure) => {
    const name = procedure.description ? `${procedure.name} (${procedure.description})` : procedure.name;
    const quantity = Number(procedure.quantity) > 1 ? ` x${procedure.quantity}` : "";
    return procedure.isExtra === false
        ? `${name}${quantity}`
        : `${name}${quantity} — ${formatNumber((Number(procedure.unitPrice) || 0) * (Number(procedure.quantity) || 1))} ₫`;
};

// One previous visit, everything done that day (medical-records/examinations/{id}): reason, services, diagnoses, the
// sessions done with their procedures, the plans, the prescription, the reviewed X-ray images and the addenda.
export const getVisitDetail = async (_id, visitId) => {
    const response = await call(() => api.get(`/api/medical-records/examinations/${visitId}`));
    if (!response.success) return failure("Không tìm thấy chi tiết lần khám này.");
    const visit = response.data;
    const prescription = visit.prescriptions?.[0];
    return success({
        id: visit.id,
        date: visit.appointmentDate ? visit.appointmentDate.split("-").reverse().join("/") : "",
        doctor: visit.doctorName ?? "",
        service: (visit.services ?? []).join(", "),
        reason: visit.chiefComplaint ?? "",
        notes: visit.clinicalNotes ?? "",
        nextVisit: visit.followUpDate ? visit.followUpDate.split("-").reverse().join("/") : "",
        diagnoses: (visit.diagnoses ?? []).map((item) => ({ id: item.id, code: item.diagnosisCode ?? "", name: item.diagnosisName ?? "", teeth: (item.teeth ?? []).join(", ") })),
        // Sessions of a plan done in this visit: "Buổi 1 · Trám răng" with its procedures, result and note
        sessions: (visit.sessions ?? []).map((session) => ({
            id: session.stageId,
            title: [`Buổi ${session.stageNumber}`, session.stageName].filter(Boolean).join(" · "),
            plan: session.planName ?? "",
            inProgress: session.stageStatus === "InProgress",
            procedures: (session.procedures ?? []).map(procedureText),
            result: session.result ?? "",
            note: session.notes ?? "",
        })),
        plans: (visit.treatmentPlans ?? [])
            .filter((plan) => VISIT_PLAN_STATUS[plan.status])
            .map((plan) => ({
                id: plan.id,
                code: `KH${String(plan.id).padStart(6, "0")}`,
                name: plan.planName ?? "",
                status: VISIT_PLAN_STATUS[plan.status],
                start: shortDate(plan.createdAt),
                done: plan.completedStages ?? 0,
                total: Math.max(0, (plan.totalStages ?? 0) - (plan.cancelledStages ?? 0)),
            })),
        prescription: prescription
            ? {
                  note: prescription.notes ?? "",
                  items: (prescription.items ?? []).map((med, index) => ({
                      id: med.id ?? index,
                      name: med.medicationName ?? med.name ?? "",
                      strength: med.strength ?? "",
                      quantity: med.quantity ?? "",
                      usage: [[med.dosage, med.frequency].filter(Boolean).join(" · "), med.duration, med.instructions].filter(Boolean).join(", "),
                  })),
              }
            : null,
        // Same shape as the films of the medical book (ImagingPanel): the picture is read with the sign-in token
        films: (visit.images ?? []).map((image) => ({
            id: image.resultId,
            status: "concluded",
            date: shortDate(image.createdAt),
            type: imagingTypeLabel(image.imagingType),
            area: image.targetArea ?? "",
            doctor: image.reviewedByDoctorName ?? visit.doctorName ?? "",
            result: image.doctorNotes ?? "",
            fileUrl: `/api/imaging-results/${image.resultId}/file`,
        })),
        addenda: (visit.addenda ?? []).map(toAddendum),
    });
};

// ---- Step 2 "Khám & Chẩn đoán": saved field by field (content, tooth findings, diagnoses) ----

const serverId = (id) => (typeof id === "number" ? id : (state.ids.get(id) ?? null));

const sameEntry = (a, b) =>
    Number(a.tooth) === Number(b.tooth) && a.condition === b.condition && (a.note ?? "") === (b.note ?? "") && Boolean(a.replaced) === Boolean(b.replaced) &&
    [...(a.surfaces ?? [])].sort().join() === [...(b.surfaces ?? [])].sort().join();

const sameDiagnosis = (a, b) => a.code === b.code && (a.note ?? "") === (b.note ?? "") && [...(a.teeth ?? [])].sort().join() === [...(b.teeth ?? [])].sort().join();

const findingBody = (entry) => ({
    toothNumber: String(entry.tooth),
    condition: entry.condition,
    surfaces: entry.surfaces ?? [],
    notes: entry.note || null,
    isReplaced: Boolean(entry.replaced),
});

const diagnosisBody = (diagnosis) => ({
    diagnosisCode: diagnosis.code,
    diagnosisName: diagnosis.name || diagnosis.code,
    description: diagnosis.note || null,
    teeth: diagnosis.teeth ?? [],
});

// Saves one list (findings or diagnoses) against what the server has: new ones are added, changed ones updated,
// removed ones deleted. Ids made on screen are matched to the server ids the add returned.
const syncList = async ({ examinationId, path, current, saved, same, body, newIdOf }) => {
    const savedById = new Map(saved.map((item) => [item.id, item]));
    const keep = new Set();
    for (const item of current) {
        const id = serverId(item.id);
        if (id == null) {
            const response = await call(() => api.post(`/api/examinations/${examinationId}/${path}`, body(item)));
            if (!response.success) return response;
            const added = newIdOf(response.data, item);
            if (added != null) {
                state.ids.set(item.id, added);
                keep.add(added);
            }
            continue;
        }
        keep.add(id);
        const before = savedById.get(id);
        if (before && same(before, item)) continue;
        const response = await call(() => api.put(`/api/examinations/${examinationId}/${path}/${id}`, body(item)));
        if (!response.success) return response;
    }
    for (const item of saved) {
        if (keep.has(item.id)) continue;
        const response = await call(() => api.delete(`/api/examinations/${examinationId}/${path}/${item.id}`));
        if (!response.success && response.status !== 404) return response;
    }
    return success(null);
};

// The id the server gave to the item just added: the newest one that is not known yet and matches it.
const newestUnknown = (list, matches) => {
    const known = new Set(state.ids.values());
    return [...list].reverse().find((item) => !known.has(item.id) && matches(item))?.id ?? null;
};

// Draft save of step 2. exam: { symptoms, note, entries, films, diagnoses }.
export const saveExamDraft = async (id, exam) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    const examinationId = item.examinationId;
    const saved = state.saved.get(examinationId) ?? { symptoms: [], note: "", entries: [], diagnoses: [], chiefComplaint: "" };
    const chiefComplaint = exam.chiefComplaint ?? "";

    // The content call replaces the reason, the notes and the symptoms together
    if (chiefComplaint !== saved.chiefComplaint || exam.note !== saved.note || exam.symptoms.join("|") !== saved.symptoms.join("|")) {
        const response = translate(
            await call(() =>
                api.put(`/api/examinations/${examinationId}/content`, {
                    chiefComplaint: chiefComplaint.trim() || null,
                    clinicalNotes: exam.note || null,
                    symptoms: exam.symptoms,
                }),
            ),
        );
        if (!response.success) return response;
    }

    const syncFindings = () =>
        syncList({
            examinationId,
            path: "tooth-findings",
            current: exam.entries,
            saved: saved.entries.map((entry) => ({ ...entry, id: serverId(entry.id) ?? entry.id })),
            same: sameEntry,
            body: findingBody,
            newIdOf: (list, entry) =>
                newestUnknown(list, (finding) => finding.toothNumber === String(entry.tooth) && finding.condition === entry.condition.trim()),
        });
    const syncDiagnoses = () =>
        syncList({
            examinationId,
            path: "diagnoses",
            current: exam.diagnoses,
            saved: saved.diagnoses.map((diagnosis) => ({ ...diagnosis, id: serverId(diagnosis.id) ?? diagnosis.id })),
            same: sameDiagnosis,
            body: diagnosisBody,
            newIdOf: (list, diagnosis) => newestUnknown(list, (item) => (item.diagnosisCode ?? "") === diagnosis.code.toUpperCase()),
        });

    // Teeth are saved before the diagnoses that name them. A tooth taken out of a diagnosis and removed in the same
    // save is still part of the saved diagnosis: the diagnoses are saved first, then the tooth again.
    let findings = await syncFindings();
    if (!findings.success && /part of a diagnosis/i.test(findings.message ?? "")) {
        const first = await syncDiagnoses();
        if (!first.success) return translate(first);
        findings = await syncFindings();
    }
    if (!findings.success) return translate(findings);

    const diagnoses = await syncDiagnoses();
    if (!diagnoses.success) return translate(diagnoses);

    state.saved.set(examinationId, {
        symptoms: [...exam.symptoms],
        note: exam.note,
        entries: exam.entries.map((entry) => ({ ...structuredClone(entry), id: serverId(entry.id) ?? entry.id })),
        diagnoses: exam.diagnoses.map((diagnosis) => ({ ...structuredClone(diagnosis), id: serverId(diagnosis.id) ?? diagnosis.id })),
        films: exam.films,
        chiefComplaint,
    });
    return success({ savedAt: Date.now() });
};

// Imaging services the doctor can order, kept in the database: [{ serviceId, serviceCode, serviceName, referencePrice, modality }]
export const getImagingServices = async () => {
    const response = translate(await call(() => api.get("/api/imaging-requests/services")));
    return response.success ? { ...response, data: response.data ?? [] } : response;
};

// Sends an X-ray order to the imaging technician: one request per ordered service, each with its own area and request.
// request: { items: [{ code (service code), area, note, imageCount }], needPrint }. Returns the new films.
// The patient then leaves the room for the imaging queue and comes back to the top of this queue once the film is done.
export const requestXray = async (id, request) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    if (!request.items?.length || request.items.some((order) => !order.area?.trim())) return failure("Chọn loại chụp và vùng / răng cần chụp.");

    const films = [];
    for (const order of request.items) {
        const purpose = [order.note?.trim(), request.needPrint ? "Bệnh nhân cần in ảnh" : ""].filter(Boolean).join(" · ");
        const response = translate(
            await call(() =>
                api.post(`/api/examinations/${item.examinationId}/imaging-requests`, {
                    imagingType: order.code,
                    targetArea: order.area.trim(),
                    clinicalIndication: purpose || "Theo chỉ định của bác sĩ",
                    imageCount: order.imageCount ?? 1,
                }),
            ),
        );
        if (!response.success) {
            return films.length ? success(films, `Đã gửi ${films.length} yêu cầu; yêu cầu còn lại lỗi: ${response.message}`) : response;
        }
        films.push(toFilm(response.data));
    }
    return success(films, `Đã gửi ${films.length} yêu cầu chụp tới kỹ thuật viên. Bệnh nhân sang phòng chụp, chụp xong sẽ quay lại hàng chờ khám.`);
};

// ---- Step 1 "Lập hồ sơ bệnh án": the patient's medical history ----

// Draft save of step 1. history: { allergies, conditions, dental }. Every item the patient's record does not have yet
// becomes a medical profile (POST patients/{id}/medical-profiles). The backend cannot remove a profile, so an item
// already saved stays (the screen locks it). data.saved: the items now in the record, by group.
const writeHistory = async (item, history) => {
    const local = localOf(item);
    local.history = structuredClone(history);
    const saved = structuredClone(local.historySaved ?? { allergies: [], conditions: [], dental: [] });

    for (const group of HISTORY_GROUPS) {
        for (const title of history[group.key] ?? []) {
            if (!title.trim() || saved[group.key].some((existing) => sameTitle(existing, title))) continue;
            const response = translate(
                await call(() =>
                    api.post(`/api/patients/${item.patientId}/medical-profiles`, {
                        recordType: group.recordType,
                        title: title.trim().slice(0, 200),
                        description: group.description,
                        status: "Active",
                    }),
                ),
            );
            if (!response.success) {
                local.historySaved = saved;
                return response;
            }
            saved[group.key].push(title.trim());
        }
    }
    local.historySaved = saved;
    return success({ savedAt: Date.now(), saved: structuredClone(saved) });
};

const historySaves = new Map(); // patientId → the step 1 save on its way (one after another)

export const saveMedicalHistory = async (id, history) => {
    const item = itemOf(id);
    if (!item?.patientId) return failure("Không tìm thấy hồ sơ của bệnh nhân này.");
    const previous = historySaves.get(item.patientId) ?? Promise.resolve();
    const next = previous.then(() => writeHistory(item, history));
    historySaves.set(item.patientId, next.catch(() => null));
    return next;
};

// Step 3 draft save. plan: { services: [...] } (see utils/examination). The plan of the visit is created on the first
// save that has a session (POST examinations/{id}/treatment-plans), then replaced as a whole (PUT treatmentplans/{id}):
// the stages are the sessions in treatment order, a session that is no longer there is removed by the backend.
// A plan the patient agreed to (Approved, InProgress) is changed with a new version (POST treatmentplans/{id}/versions):
// the sessions done or cancelled stay in the old version, the others move to the new one.
const PLAN_VISIT_GONE = "Lượt khám này không còn tồn tại. Tải lại trang để xem hàng chờ mới nhất.";
const PLAN_GONE = "Phương án đã lưu không còn tồn tại. Tải lại trang để lập lại phương án.";

const writePlan = async (item, plan) => {
    const examinationId = item.examinationId;
    const saved = state.plans.get(examinationId);
    const version = Boolean(saved && PLAN_AGREED_STATUSES.includes(saved.status));
    const stillOpen = (session) => {
        const stageId = state.stageIds.get(session.id);
        return !stageId || STAGE_OPEN_STATUSES.includes(state.stageStatus.get(stageId));
    };
    const sessions = plan.services
        .flatMap((service) => service.sessions.map((session) => ({ service, session })))
        .filter(({ session }) => !version || stillOpen(session));
    if (!sessions.length) {
        if (version) return failure("Phương án mới cần ít nhất 1 buổi chưa làm.");
        // Every service taken out: the draft saved before is thrown away, so the visit is no longer held by it
        if (saved && saved.status === "Draft") {
            const removed = translate(await call(() => api.delete(`/api/treatmentplans/${saved.id}`)));
            if (!removed.success) return removed;
            state.plans.delete(examinationId);
            localOf(item).plan = { ...structuredClone(plan), planId: undefined, status: undefined };
        }
        return success({ savedAt: Date.now(), plan: structuredClone(localOf(item).plan) });
    }

    const dateErrors = Object.values(validatePlan(plan.services, (service) => typesOf(service.serviceId), getClinicToday()).sessions).some((errors) => errors.date);
    if (dateErrors) return failure("Ngày dự kiến chưa hợp lệ: không được ở quá khứ và phải theo thứ tự các buổi.");

    if (saved && !version && !PLAN_EDITABLE_STATUSES.includes(saved.status)) return failure("Phương án đã kết thúc, không sửa được nữa.");

    // A new plan has no stage ids yet; an update sends the id of every stage it keeps. The backend prices the service from
    // the type (or service) price × quantity; a session's cost is sent only when the doctor typed it.
    const stages = sessions.map(({ service, session }) => {
        const typeId = service.typeId || session.typeId;
        return {
            ...(saved && { id: state.stageIds.get(session.id) ?? null }),
            serviceId: service.serviceId,
            stageName: session.title.trim() || null,
            description: session.note?.trim() || null,
            serviceVariantId: typeId ? Number(typeId) : null,
            quantity: Number(service.quantity) || 1,
            scheduledDate: session.date || null,
            // A session filled in from the template is sent with its share, so the backend keeps the template's split
            cost: (session.costEdited || session.percent != null) && Number.isFinite(session.cost) ? session.cost : null,
            // No length typed in the plan: the booking uses the service's estimate
            durationMinutes: null,
            // Left out, the backend gives the session to the doctor making the plan
            assignedDoctorId: session.doctorId ? Number(session.doctorId) : null,
        };
    });
    const names = plan.services.filter((service) => service.sessions.length).map((service) => service.name);
    const body = { planName: `Phương án điều trị · ${names.join(", ")}`.slice(0, 200), description: null, stages };

    const response = translate(
        await call(() =>
            version
                ? api.post(`/api/treatmentplans/${saved.id}/versions`, body)
                : saved
                  ? api.put(`/api/treatmentplans/${saved.id}`, body)
                  : api.post(`/api/examinations/${examinationId}/treatment-plans`, body),
        ),
    );
    if (!response.success && response.status === 404) {
        // The visit is gone (ended and removed elsewhere): nothing left to save to
        if (!saved) return failure(PLAN_VISIT_GONE);
        // The saved plan was removed elsewhere (another tab, the front desk): forget it and save the screen's plan as a new
        // draft of this visit, once; its sessions get new stages
        state.plans.delete(examinationId);
        for (const { session } of sessions) state.stageIds.delete(session.id);
        if (version) return failure(PLAN_GONE);
        return writePlan(item, plan);
    }
    if (!response.success) return response;

    // The backend numbers the stages in the order they were sent: remember which stage each session became
    const result = response.data;
    const ordered = [...result.stages].sort((a, b) => a.stageNumber - b.stageNumber);
    // The cost of each session as the backend priced it
    const costs = new Map();
    sessions.forEach(({ session }, index) => {
        if (!ordered[index]) return;
        if (ordered[index].estimatedCost != null) costs.set(session.id, Number(ordered[index].estimatedCost));
        state.stageIds.set(session.id, ordered[index].id);
        state.stageStatus.set(ordered[index].id, ordered[index].stageStatus);
        state.stageVisits.set(ordered[index].id, ordered[index].appointmentId ?? null);
    });
    state.plans.set(examinationId, { id: result.treatmentPlanId, status: result.status });
    const local = localOf(item);
    const services = structuredClone(plan.services).map((service) => ({
        ...service,
        sessions: service.sessions.map((session) => (costs.has(session.id) ? { ...session, cost: costs.get(session.id) } : session)),
    }));
    local.plan = { ...structuredClone(plan), services, planId: result.treatmentPlanId, status: result.status, code: `KH${String(result.treatmentPlanId).padStart(6, "0")}` };
    // A new version keeps only the sessions still to come: the screen shows the plan as now saved
    if (version) local.plan = planFromApi(result, item, local.plan.doctorName);
    return success({ savedAt: Date.now(), plan: structuredClone(local.plan) });
};

export const saveTreatmentPlan = async (id, plan) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    // One save at a time per plan, so a quick second change never creates a second plan
    const previous = state.planSaves.get(item.examinationId) ?? Promise.resolve();
    const next = previous.then(() => writePlan(item, plan));
    state.planSaves.set(item.examinationId, next.catch(() => null));
    return next;
};

// "Lưu phương án điều trị": the plan is talked over with the patient in the room; the doctor ticks the services the patient
// agreed to (acceptedServiceIds, the screen's service ids; all of them when left out) and saves it as the plan to follow.
// Moves it Draft → Proposed → Approved so the treatment step can start its first session. The services not ticked are
// cancelled by the backend (recorded as refused) and leave the screen's plan; each session is paid after it is done.
export const confirmTreatmentPlan = async (id, plan, acceptedServiceIds = null) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    const saved = await saveTreatmentPlan(id, plan);
    if (!saved.success && !/không sửa được nữa/.test(saved.message ?? "")) return saved;

    const current = state.plans.get(item.examinationId);
    if (!current) return failure("Chưa có buổi điều trị nào để gửi.");
    if (current.status === "Draft") {
        const proposed = translate(await call(() => api.post(`/api/treatmentplans/${current.id}/propose`)));
        if (!proposed.success) return proposed;
        current.status = proposed.data.status;
    }
    const local = localOf(item);
    const declined = acceptedServiceIds ? local.plan.services.filter((service) => !acceptedServiceIds.includes(service.id)) : [];
    if (current.status === "Proposed") {
        const acceptedStageIds = acceptedServiceIds
            ? local.plan.services
                  .filter((service) => acceptedServiceIds.includes(service.id))
                  .flatMap((service) => service.sessions.map((session) => state.stageIds.get(session.id)))
                  .filter(Boolean)
            : null;
        const approved = translate(await call(() => api.post(`/api/treatmentplans/${current.id}/approve`, { acceptedStageIds })));
        if (!approved.success) return approved;
        current.status = approved.data.status;
    }
    const services = local.plan.services.filter((service) => !declined.includes(service));
    local.plan = { ...local.plan, services, status: current.status };
    return success(structuredClone(local.plan), "Đã lưu phương án điều trị.");
};

// ---- Step 4 "Thực hiện điều trị": today's session is one stage of the approved plan ----
// The stage keeps its procedures (TreatmentStageProcedures: name, unit, quantity, unit price), its result and the doctor's
// note. The backend works out the actual cost from the procedures; the planned cost (EstimatedCost) is left as it is.

// A session saved before procedures had their own table kept them as lines of its note ("• Trám răng 36 — 400.000 ₫")
const ITEM_LINE = /^• (.+) — ([\d.,]+) ₫$/;

function treatmentFromStage(stage) {
    const createdAt = new Date().toISOString();
    const result = stage.result ?? "";
    if (stage.procedures?.length) {
        const items = stage.procedures.map((procedure) => ({
            id: `item-${procedure.id}`,
            procedureId: procedure.procedureId ?? null,
            serviceId: procedure.serviceId ?? null,
            serviceVariantId: procedure.serviceVariantId ?? null,
            name: procedure.name,
            unit: procedure.unit,
            description: procedure.description ?? "",
            quantity: procedure.quantity,
            unitPrice: Number(procedure.unitPrice) || 0,
            isExtra: procedure.isExtra !== false,
            priceNote: procedure.priceNote ?? "",
            createdAt,
        }));
        return { items, result, note: stage.notes ?? "" };
    }
    const lines = String(stage.notes ?? "").split("\n");
    const items = [];
    let index = 0;
    for (; index < lines.length; index += 1) {
        const match = lines[index].match(ITEM_LINE);
        if (!match) break;
        items.push({ id: `item-${index}`, name: match[1], unit: "Lần", quantity: 1, isExtra: true, createdAt });
    }
    return { items, result, note: lines.slice(index).join("\n").trim() };
}

// What the stage is saved with (PATCH stages/{id} and its complete)
const stageBody = (treatment) => ({
    notes: treatment.note?.trim() ?? "",
    result: treatment.result?.trim() ?? "",
    // Picked by its service and type (serviceId, serviceVariantId), or typed by the doctor ("Khác": name only; procedureId on
    // those recorded from the old list). A procedure of the plan is recorded without a price; an extra (phát sinh) is
    // charged on top of the session's share
    procedures: treatment.items.map((item) => {
        const isExtra = item.isExtra !== false;
        return {
            procedureId: item.serviceId ? null : (item.procedureId ?? null),
            serviceId: item.serviceId ?? null,
            serviceVariantId: item.serviceId ? (item.serviceVariantId ?? null) : null,
            name: item.name.trim(),
            unit: item.unit,
            description: item.description?.trim() || null,
            quantity: item.quantity,
            isExtra,
            unitPrice: isExtra ? Number(item.unitPrice) || 0 : null,
            priceNote: isExtra ? item.priceNote?.trim() || null : null,
        };
    }),
});

// Today's stage and the plan it belongs to, or why the session cannot be saved to the backend
const sessionStage = (item, treatment) => {
    const plan = state.plans.get(item.examinationId);
    const stageId = state.stageIds.get(treatment.sessionId);
    if (!plan || !stageId) return { error: "Phương án điều trị chưa được lưu. Quay lại bước Phương án điều trị." };
    if (!["Approved", "InProgress"].includes(plan.status)) return { error: "Phương án điều trị chưa được lưu. Quay lại bước Phương án điều trị và bấm Lưu phương án điều trị." };
    return { plan, stageId };
};

// Today's session already started in this visit: its stage in progress or done, or "Thực hiện buổi này hôm nay" already
// chosen in this visit (the stage records the visit; it stays Scheduled until something is saved for it). id: the visit (queue id).
export const isTodaySessionStarted = (id, sessionId) => {
    const stageId = state.stageIds.get(sessionId);
    if (["InProgress", "Completed"].includes(state.stageStatus.get(stageId))) return true;
    const visit = state.stageVisits.get(stageId);
    return visit != null && Number(visit) === Number(id);
};

// "Thực hiện buổi này hôm nay" (POST stages/{id}/do-today): the session is done in this visit; it is paid at the end of
// the visit, after it is done.
export const doSessionToday = async (id, sessionId) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    const { plan, stageId, error } = sessionStage(item, { sessionId });
    if (error) return failure(error);
    const response = translate(
        await call(() => api.post(`/api/treatmentplans/${plan.id}/stages/${stageId}/do-today`, { examinationId: item.examinationId })),
    );
    if (!response.success) return response;
    plan.status = response.data.plan?.status ?? plan.status;
    state.stageVisits.set(stageId, item.appointmentId);
    return success(null);
};

// Marks the stage in progress the first time something is saved for it (StartStage)
const ensureStageStarted = async (plan, stageId) => {
    if (state.stageStatus.get(stageId) === "InProgress") return success(null);
    const response = translate(await call(() => api.post(`/api/treatmentplans/${plan.id}/stages/${stageId}/start`)));
    if (!response.success) return response;
    state.stageStatus.set(stageId, "InProgress");
    plan.status = response.data.status;
    return response;
};

const writeTreatment = async (item, treatment) => {
    // A session already completed is not saved again (e.g. the last autosave when the tab closes after "Chuyển sang Đơn thuốc")
    if (state.stageStatus.get(state.stageIds.get(treatment.sessionId)) === "Completed") return success({ savedAt: Date.now() });
    const local = localOf(item);
    local.treatment = structuredClone(treatment);
    // Nothing done yet: the session is not started
    if (!treatment.items.length && !treatment.note?.trim() && !treatment.result?.trim()) return success({ savedAt: Date.now() });

    const { plan, stageId, error } = sessionStage(item, treatment);
    if (error) return failure(error);
    const started = await ensureStageStarted(plan, stageId);
    if (!started.success) return started;

    const response = translate(
        await call(() =>
            api.patch(`/api/treatmentplans/${plan.id}/stages/${stageId}`, stageBody(treatment)),
        ),
    );
    return response.success ? success({ savedAt: Date.now() }) : response;
};

// One save at a time per visit, in the order they were made
const queueTreatment = (item, work) => {
    const previous = state.treatmentSaves.get(item.examinationId) ?? Promise.resolve();
    const next = previous.then(work);
    state.treatmentSaves.set(item.examinationId, next.catch(() => null));
    return next;
};

// "Hẹn tái khám" of the visit, from the prescription step: only the day (PUT examinations/{id}/follow-up); the front desk
// books the time and confirms it with the patient. date: "yyyy-mm-dd", or null for no follow-up. Saved at once.
export const saveFollowUpDate = async (id, date) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    const response = translate(await call(() => api.put(`/api/examinations/${item.examinationId}/follow-up`, { followUpDate: date ?? null })));
    if (!response.success) return response;
    const local = localOf(item);
    local.treatment = { ...local.treatment, followUp: date ? { date } : null };
    return success({ date }, date ? "Đã hẹn ngày tái khám." : "Đã bỏ hẹn tái khám.");
};

// Draft save of step 4. treatment: { sessionId, items: [procedure], result, note, followUp }.
export const saveTreatmentDraft = async (id, treatment) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    return queueTreatment(item, () => writeTreatment(item, treatment));
};

// Leaving step 4 for the prescription: saves the session and completes its stage (CompleteStage). Returns the updated plan.
export const completeTreatmentSession = async (id, treatment) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    if (!treatment.items.length) return failure("Thêm ít nhất một thủ thuật đã thực hiện.");

    return queueTreatment(item, async () => {
        const saved = await writeTreatment(item, treatment);
        if (!saved.success) return saved;
        const { plan, stageId } = sessionStage(item, treatment);

        const completed = translate(
            await call(() =>
                api.post(`/api/treatmentplans/${plan.id}/stages/${stageId}/complete`, stageBody(treatment)),
            ),
        );
        if (!completed.success) return completed;
        state.stageStatus.set(stageId, "Completed");
        plan.status = completed.data.status;

        const local = localOf(item);
        const service = local.plan.services.find((entry) => entry.sessions.some((session) => session.id === treatment.sessionId));
        if (service) {
            service.sessions = service.sessions.map((session) => (session.id === treatment.sessionId ? { ...session, status: "done", actualDate: getClinicToday() } : session));
            service.status = service.sessions.every((session) => session.status === "done") ? "done" : "inProgress";
        }
        local.plan = { ...local.plan, status: plan.status };
        // The next visit starts a new session
        local.treatment = structuredClone(EMPTY_TREATMENT_DRAFT);
        return success(structuredClone(local.plan));
    });
};

// ---- Step 5 "Kê đơn thuốc": the prescription of the visit (ExaminationsController prescription endpoints) ----
// Saved like step 2: each medicine added, changed or removed against what the backend has, then the note. Every call
// answers with the whole prescription. A finalized prescription is read only until it is reopened.

const toPrescriptionItem = (item) => ({
    id: item.id,
    medicationName: item.medicationName ?? "",
    dosage: item.dosage ?? "",
    frequency: item.frequency ?? "",
    duration: item.duration ?? "",
    quantity: item.quantity ?? null,
    instructions: item.instructions ?? "",
});

function toPrescription(prescription) {
    return { items: (prescription.items ?? []).map(toPrescriptionItem), notes: prescription.notes ?? "", status: prescription.status || "Draft" };
}

const prescriptionItemBody = (item) => ({
    medicationName: item.medicationName.trim(),
    dosage: item.dosage?.trim() || null,
    frequency: item.frequency?.trim() || null,
    duration: item.duration?.trim() || null,
    quantity: Number.isFinite(item.quantity) ? item.quantity : null,
    instructions: item.instructions?.trim() || null,
});

const sameItem = (a, b) =>
    JSON.stringify(prescriptionItemBody({ ...a, medicationName: a.medicationName ?? "" })) === JSON.stringify(prescriptionItemBody({ ...b, medicationName: b.medicationName ?? "" }));

const writePrescription = async (item, prescription) => {
    const examinationId = item.examinationId;
    const saved = state.prescriptions.get(examinationId) ?? { items: [], notes: "", status: "Draft" };
    if (saved.status === "Finalized") return failure("Đơn thuốc đã được chốt. Mở lại đơn để sửa.");
    const base = `/api/examinations/${examinationId}/prescription`;
    const savedById = new Map(saved.items.map((entry) => [entry.id, entry]));
    const keep = new Set();

    for (const entry of prescription.items) {
        const id = typeof entry.id === "number" ? entry.id : (state.ids.get(entry.id) ?? null);
        if (id == null) {
            const response = translate(await call(() => api.post(`${base}/items`, prescriptionItemBody(entry))));
            if (!response.success) return response;
            // A new medicine goes to the end of the list: the last one the backend sends is the one just added
            const added = response.data.items?.[response.data.items.length - 1]?.id;
            if (added != null) {
                state.ids.set(entry.id, added);
                keep.add(added);
            }
            continue;
        }
        keep.add(id);
        const before = savedById.get(id);
        if (before && sameItem(before, entry)) continue;
        const response = translate(await call(() => api.put(`${base}/items/${id}`, prescriptionItemBody(entry))));
        if (!response.success) return response;
    }
    for (const entry of saved.items) {
        if (keep.has(entry.id)) continue;
        const response = translate(await call(() => api.delete(`${base}/items/${entry.id}`)));
        if (!response.success && response.status !== 404) return response;
    }
    if ((prescription.notes ?? "") !== saved.notes) {
        const response = translate(await call(() => api.put(base, { notes: prescription.notes?.trim() ?? "" })));
        if (!response.success) return response;
    }

    state.prescriptions.set(examinationId, {
        items: prescription.items.map((entry) => ({ ...toPrescriptionItem(entry), id: typeof entry.id === "number" ? entry.id : state.ids.get(entry.id) })),
        notes: prescription.notes ?? "",
        status: "Draft",
    });
    const local = localOf(item);
    local.prescription = structuredClone(prescription);
    return success({ savedAt: Date.now() });
};

const queuePrescription = (item, work) => {
    const previous = state.prescriptionSaves.get(item.examinationId) ?? Promise.resolve();
    const next = previous.then(work);
    state.prescriptionSaves.set(item.examinationId, next.catch(() => null));
    return next;
};

// The prescription the backend answered with becomes the saved one and the screen's copy
const takePrescription = (item, response, message) => {
    if (!response.success) return response;
    const prescription = toPrescription(response.data);
    state.prescriptions.set(item.examinationId, structuredClone(prescription));
    localOf(item).prescription = structuredClone(prescription);
    return success(prescription, message);
};

// Draft save of step 5. prescription: { items: [{ id, medicationName, dosage, frequency, duration, quantity, instructions }], notes, status }.
export const savePrescriptionDraft = async (id, prescription) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    return queuePrescription(item, () => writePrescription(item, prescription));
};

// "Hoàn tất": saves, then finalizes a prescription that has medicines (the visit cannot end on a draft with medicines;
// an empty draft is simply dropped by the backend). Returns the prescription.
export const finalizePrescription = async (id, prescription) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    return queuePrescription(item, async () => {
        const current = state.prescriptions.get(item.examinationId);
        if (current?.status === "Finalized") return success(structuredClone(current));
        const saved = await writePrescription(item, prescription);
        if (!saved.success) return saved;
        if (!prescription.items.length) return success(structuredClone(state.prescriptions.get(item.examinationId)));
        const response = translate(await call(() => api.post(`/api/examinations/${item.examinationId}/prescription/finalize`)));
        return takePrescription(item, response, "Đã chốt đơn thuốc.");
    });
};

// "Mở lại đơn": a finalized prescription goes back to draft so it can be changed.
export const reopenPrescription = async (id) => {
    const item = itemOf(id);
    if (!item?.examinationId) return failure("Lượt khám này không còn mở.");
    return queuePrescription(item, async () =>
        takePrescription(item, translate(await call(() => api.post(`/api/examinations/${item.examinationId}/prescription/reopen`))), "Đã mở lại đơn thuốc."),
    );
};
