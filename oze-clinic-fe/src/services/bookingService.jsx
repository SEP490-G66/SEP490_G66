import api from "./api";
import { call } from "./receptionService";
import { loadCatalog } from "./dentalService";
import { getDependents } from "./dependentService";
import { getClinicToday } from "../utils/format";
import { ROOM_TYPES } from "../utils/constants/room";
import { APPOINTMENT_STATUS, BOOKING_ERROR_CODE, BOOKING_TEXT, GUEST_BOOKING_TEXT, RECEPTION_BOOKING_TEXT } from "../utils/messages";

const READ = { skipErrorPage: true };

// A booking carries the key of its attempt in the Idempotency-Key header: the server saves the same attempt once,
// so a double click or a retry after a lost answer gets the booking already made instead of a second one
const IDEMPOTENCY_HEADER = "Idempotency-Key";
const splitKey = ({ idempotencyKey, ...body }) => [body, idempotencyKey ? { ...READ, headers: { [IDEMPOTENCY_HEADER]: idempotencyKey } } : READ];

const LIST_PARAMS = { indexes: null };

const PAGE_SIZE = 100;

const NO_PROFILE = "no patient profile is linked";

const UNFINISHED_STATUSES = new Set([APPOINTMENT_STATUS.PENDING, APPOINTMENT_STATUS.CONFIRMED, APPOINTMENT_STATUS.CHECKED_IN, APPOINTMENT_STATUS.IN_SERVICE]);

const failure = (code = BOOKING_ERROR_CODE.GENERIC, extra = {}) => ({ success: false, message: null, data: null, code, ...extra });

const success = (data) => ({ success: true, message: null, code: null, data });

const abortError = () => new DOMException("Aborted", "AbortError");

const listOf = (data) => (Array.isArray(data) ? data : (data?.items ?? []));

const toLocalPhone = (phone) => (phone ?? "").replace(/^\+84/, "0");

const SERVER_ERRORS = [
    ["no longer available", BOOKING_ERROR_CODE.SLOT_NOT_AVAILABLE],
    ["cannot be in the past", BOOKING_ERROR_CODE.PAST_DATE],
    ["too far in advance", BOOKING_ERROR_CODE.TOO_FAR_AHEAD],
    ["variant is not available", BOOKING_ERROR_CODE.VARIANT_INACTIVE],
    ["service is not available", BOOKING_ERROR_CODE.VARIANT_INACTIVE],
];

const PATIENT_ERRORS = [
    ["not finished", BOOKING_ERROR_CODE.HAS_UNFINISHED],
    [NO_PROFILE, BOOKING_ERROR_CODE.PROFILE_NOT_FOUND],
    ["verify your phone number", BOOKING_ERROR_CODE.PHONE_NOT_VERIFIED],
    ["has no date of birth", BOOKING_ERROR_CODE.BIRTHDATE_MISSING],
];

// The patient is in the middle of a treatment plan: only its sessions can be booked (by the clinic)
const ACTIVE_PLAN = "undergoing a treatment plan";

// The patient booked for (a family member) is under the minimum booking age
const TOO_YOUNG = "at least 3 years old";

const PATIENT_TEXTS = [
    [ACTIVE_PLAN, BOOKING_TEXT.ERROR_ACTIVE_PLAN],
    [TOO_YOUNG, BOOKING_TEXT.ERROR_TOO_YOUNG],
];

const GUEST_ERRORS = [
    ["not finished", GUEST_BOOKING_TEXT.ERROR_HAS_UNFINISHED],
    [ACTIVE_PLAN, GUEST_BOOKING_TEXT.ERROR_ACTIVE_PLAN],
    ["more than one patient record", GUEST_BOOKING_TEXT.ERROR_MULTIPLE_RECORDS],
    ["phone number is invalid", GUEST_BOOKING_TEXT.ERROR_PHONE],
    ["email is invalid", GUEST_BOOKING_TEXT.ERROR_EMAIL],
    [TOO_YOUNG, GUEST_BOOKING_TEXT.ERROR_TOO_YOUNG],
];

const toFailure = (result, { codes = [], texts = [] } = {}) => {
    const message = String(result?.message ?? "").toLowerCase();
    const known = result?.code && Object.values(BOOKING_ERROR_CODE).includes(result.code) ? result.code : null;
    if (known) return failure(known);
    const coded = [...SERVER_ERRORS, ...codes].find(([text]) => message.includes(text));
    if (coded) return failure(coded[1]);
    const text = texts.find(([part]) => message.includes(part));
    return text ? failure(null, { submitError: text[1] }) : failure();
};

// The general exam is in every appointment and X-ray is ordered by the doctor during the visit, so neither is picked here
const isBookable = (service) => !service.isMandatory && service.requiredRoomType !== ROOM_TYPES.XRAY;

const toService = (service) => ({
    id: service.serviceId,
    name: service.serviceName,
    isMandatory: Boolean(service.isMandatory),
    roomType: service.requiredRoomType ?? null,
    variants: (service.variants ?? []).map((variant) => ({ id: variant.variantId, name: variant.variantName })),
});

const toDoctor = (doctor) => ({ doctorId: doctor.doctorId, doctorName: doctor.doctorName });

// The services a patient can pick (the same list as the booking form); null when they could not be loaded
export const getBookingServices = async () => {
    const catalog = await loadCatalog();
    return catalog ? catalog.filter(isBookable).map(toService) : null;
};

// Only doctors with a shift in the bookable window: a doctor with no shift would only lead to "no free slot"
const loadDoctors = (signal) => call(() => api.get("/api/appointments/bookable-doctors", { ...READ, signal }));

export const getBookingDoctors = async ({ signal } = {}) => {
    const result = await loadDoctors(signal);
    return result.success ? success(listOf(result.data).map(toDoctor)) : failure();
};

const loadSharedContext = async (signal) => {
    // The catalog is the one the header menu already loaded, so the booking page does not ask for it a second time
    const [catalog, doctors] = await Promise.all([loadCatalog(), loadDoctors(signal)]);
    if (signal?.aborted) throw abortError();
    if (!catalog || !doctors.success) return null;
    return {
        services: catalog.filter(isBookable).map(toService),
        doctors: listOf(doctors.data).map(toDoctor),
    };
};

// One entry per start time; freeCount: how many doctors are free then
const uniqueSlots = (rows) => {
    const byStart = new Map();
    rows.forEach((row) => {
        const slot = byStart.get(row.slotStart) ?? { slotStart: row.slotStart, slotEnd: row.slotEnd, freeCount: 0 };
        slot.freeCount += 1;
        byStart.set(row.slotStart, slot);
    });
    return [...byStart.values()].sort((a, b) => a.slotStart.localeCompare(b.slotStart));
};

const loadSlots = (date, doctorId, services, signal) =>
    call(() =>
        api.get("/api/appointments/available-slots", {
            ...READ,
            signal,
            paramsSerializer: LIST_PARAMS,
            params: { Date: date, DoctorId: doctorId ?? undefined, ServiceId: services?.ServiceId, VariantId: services?.VariantId, TreatmentPlanStageId: services?.TreatmentPlanStageId ?? undefined, AppointmentId: services?.AppointmentId ?? undefined },
        })
    );

export const getBookingSlots = async ({ date, doctorId, services, signal } = {}) => {
    const result = await loadSlots(date, doctorId, services, signal);
    return result.success ? success(uniqueSlots(listOf(result.data))) : failure();
};

// The doctors with a free slot on the day for the chosen services, so the doctor list can follow the chosen day
export const getBookingDayDoctorIds = async ({ date, services, signal } = {}) => {
    const result = await loadSlots(date, null, services, signal);
    return result.success ? success([...new Set(listOf(result.data).map((slot) => slot.doctorId))]) : failure();
};

// The chosen services cannot be booked together (every day answers the same 400): say why instead of showing "no free slot"
const SERVICES_ERRORS = [
    ["different rooms", BOOKING_TEXT.SERVICES_DIFFERENT_ROOMS],
    ["choose a variant", BOOKING_TEXT.SERVICES_INVALID],
    ["only one variant", BOOKING_TEXT.SERVICES_INVALID],
    ["not available for booking", BOOKING_TEXT.SERVICES_INVALID],
    ["service not found", BOOKING_TEXT.SERVICES_INVALID],
    ["variant not found", BOOKING_TEXT.SERVICES_INVALID],
];
const servicesErrorOf = (result) => {
    const message = String(result.message ?? "").toLowerCase();
    return SERVICES_ERRORS.find(([text]) => message.includes(text))?.[1] ?? null;
};

// Free-slot count of every day from..to in ONE request (GET api/appointments/available-days); the backend reads the
// shifts and appointments of the whole range at once. days: [{ date, freeSlotCount, isWorkingDay, firstSlotStart }].
export const getBookingDays = async ({ from, to, doctorId, services, signal } = {}) => {
    const result = await call(() =>
        api.get("/api/appointments/available-days", {
            ...READ,
            signal,
            paramsSerializer: LIST_PARAMS,
            params: { From: from, To: to, DoctorId: doctorId ?? undefined, ServiceId: services?.ServiceId, VariantId: services?.VariantId, TreatmentPlanStageId: services?.TreatmentPlanStageId ?? undefined, AppointmentId: services?.AppointmentId ?? undefined },
        })
    );
    if (signal?.aborted) throw abortError();
    if (!result.success) {
        const servicesError = servicesErrorOf(result);
        return servicesError ? failure(BOOKING_ERROR_CODE.SERVICES_INVALID, { servicesError }) : failure();
    }
    return success(
        listOf(result.data).map((day) => ({
            date: day.date,
            freeSlotCount: Number(day.freeSlotCount) || 0,
            isWorkingDay: Boolean(day.isWorkingDay),
            firstSlotStart: day.firstSlotStart ?? null,
        }))
    );
};

const toBooked = (appointment = {}) => ({
    id: appointment.id ?? null,
    code: appointment.appointmentCode ?? "",
    status: appointment.status,
    date: appointment.appointmentDate,
    slotStart: appointment.timeSlotStart,
    slotEnd: appointment.timeSlotEnd,
    doctorName: appointment.doctorName,
    services: (appointment.services ?? []).map((line) => (line.variantName ? `${line.serviceName} · ${line.variantName}` : line.serviceName)),
    note: appointment.notes,
});

export const getGuestBookingContext = async ({ signal } = {}) => {
    const shared = await loadSharedContext(signal);
    return shared ? success({ ...shared, patient: null, unfinished: null }) : failure();
};

export const createGuestBooking = async (payload) => {
    const [body, options] = splitKey(payload);
    const result = await call(() => api.post("/api/appointments/guest-booking", body, options));
    return result.success ? success(toBooked(result.data)) : toFailure(result, { texts: GUEST_ERRORS });
};

const toPatient = (me) => ({
    fullName: me.fullName ?? "",
    gender: (me.gender ?? "").toLowerCase(),
    birthdate: me.dateOfBirth ?? "",
    phone: toLocalPhone(me.phoneNumber),
    email: me.email ?? "",
});

// A family profile has no contact details of its own: the clinic reaches the account holder
const toDependentPatient = (dependent) => ({
    fullName: dependent.fullName ?? "",
    gender: (dependent.gender ?? "").toLowerCase(),
    birthdate: dependent.dateOfBirth ?? "",
    phone: "",
    email: "",
    dependentId: dependent.id,
});

const loadDependent = async (patientId) => {
    if (patientId === null) return null;
    const result = await getDependents();
    return result.success ? (result.data.find((item) => item.id === patientId) ?? null) : undefined;
};

const startOf = (row) => `${row.appointmentDate} ${row.timeSlotStart ?? ""}`;

const toUnfinished = (rows, today) => {
    const row = rows
        .filter((item) => item.appointmentDate >= today && UNFINISHED_STATUSES.has(item.status))
        .sort((a, b) => startOf(a).localeCompare(startOf(b)))[0];
    return row
        ? {
              id: row.id,
              code: row.appointmentCode,
              date: row.appointmentDate,
              slotStart: row.timeSlotStart,
              slotEnd: row.timeSlotEnd ?? null,
              status: row.status,
              serviceName: row.serviceName ?? "",
              doctorName: row.doctorName ?? "",
          }
        : null;
};

const isProfileMissing = (result) => String(result?.message ?? "").toLowerCase().includes(NO_PROFILE);

// patientId: null = the account holder, otherwise one of their dependents (the phone check stays on the holder's account)
export const getPatientBookingContext = async ({ signal, patientId = null } = {}) => {
    const today = getClinicToday();
    const mineParams = { FromDate: today, PageSize: PAGE_SIZE, ...(patientId !== null && { PatientId: patientId }) };
    const [me, mine, shared, dependent] = await Promise.all([
        call(() => api.get("/api/me", { ...READ, signal })),
        call(() => api.get("/api/appointments/my", { ...READ, signal, params: mineParams })),
        loadSharedContext(signal),
        loadDependent(patientId),
    ]);
    if (signal?.aborted) throw abortError();
    if (!mine.success && isProfileMissing(mine)) return failure(BOOKING_ERROR_CODE.PROFILE_NOT_FOUND);
    if (!me.success || !mine.success || !me.data || !shared || dependent === undefined) return failure();
    if (patientId !== null && !dependent) return failure(BOOKING_ERROR_CODE.PROFILE_NOT_FOUND);
    if (me.data.phoneNumberConfirmed !== true) return failure(BOOKING_ERROR_CODE.PHONE_NOT_VERIFIED);
    const patient = dependent ? toDependentPatient(dependent) : toPatient(me.data);
    // Every booking needs the date of birth (3-year minimum): an account made with Google adds it in the profile first
    if (!dependent && !patient.birthdate) return failure(BOOKING_ERROR_CODE.BIRTHDATE_MISSING);
    return success({ ...shared, patient, unfinished: toUnfinished(listOf(mine.data), today) });
};

export const createPatientBooking = async (payload, patientId = null) => {
    const [fields, options] = splitKey(payload);
    const body = patientId === null ? fields : { ...fields, PatientId: patientId };
    const result = await call(() => api.post("/api/appointments", body, options));
    return result.success ? success(toBooked(result.data)) : toFailure(result, { codes: PATIENT_ERRORS, texts: PATIENT_TEXTS });
};

// The patient booking calls bound to a profile: the holder (null) or one of their dependents
export const getPatientBookingApi = (patientId = null) =>
    patientId === null
        ? PATIENT_BOOKING_API
        : {
              ...PATIENT_BOOKING_API,
              getContext: (options = {}) => getPatientBookingContext({ ...options, patientId }),
              create: (payload) => createPatientBooking(payload, patientId),
          };

export const GUEST_BOOKING_API = {
    getContext: getGuestBookingContext,
    getDays: getBookingDays,
    getSlots: getBookingSlots,
    getDayDoctorIds: getBookingDayDoctorIds,
    create: createGuestBooking,
};

export const PATIENT_BOOKING_API = {
    getContext: getPatientBookingContext,
    getDays: getBookingDays,
    getSlots: getBookingSlots,
    getDayDoctorIds: getBookingDayDoctorIds,
    create: createPatientBooking,
};

// ----- the receptionist books for a patient (F-APT-09): confirmed at once -----

const RECEPTION_ERRORS = [
    ["not finished", BOOKING_ERROR_CODE.HAS_UNFINISHED, RECEPTION_BOOKING_TEXT.ERROR_HAS_UNFINISHED],
    [NO_PROFILE, BOOKING_ERROR_CODE.PROFILE_NOT_FOUND, RECEPTION_BOOKING_TEXT.ERROR_PATIENT_GONE],
];

const RECEPTION_TEXTS = [
    ["more than one patient record", RECEPTION_BOOKING_TEXT.ERROR_MULTIPLE_RECORDS],
    ["phone number is invalid", RECEPTION_BOOKING_TEXT.ERROR_PHONE],
    ["email is invalid", RECEPTION_BOOKING_TEXT.ERROR_EMAIL],
    ["gender", RECEPTION_BOOKING_TEXT.ERROR_GENDER],
    [TOO_YOUNG, RECEPTION_BOOKING_TEXT.ERROR_TOO_YOUNG],
    ["has no date of birth", RECEPTION_BOOKING_TEXT.ERROR_NO_BIRTHDATE],
    ["date of birth", RECEPTION_BOOKING_TEXT.ERROR_BIRTHDATE],
    ["session was not found", RECEPTION_BOOKING_TEXT.ERROR_STAGE_NOT_FOUND],
    ["session is already done", RECEPTION_BOOKING_TEXT.ERROR_STAGE_NOT_OPEN],
    ["session already has an appointment", RECEPTION_BOOKING_TEXT.ERROR_STAGE_BOOKED],
    ["minor surgery is booked only for a treatment plan session", RECEPTION_BOOKING_TEXT.ERROR_SURGERY_NEEDS_PLAN],
    ["booked with the doctor chosen for it", RECEPTION_BOOKING_TEXT.ERROR_STAGE_DOCTOR],
    [ACTIVE_PLAN, RECEPTION_BOOKING_TEXT.ERROR_ACTIVE_PLAN],
];

export const getReceptionBookingContext = async ({ signal } = {}) => {
    const shared = await loadSharedContext(signal);
    return shared ? success({ ...shared, patient: null, unfinished: null }) : failure();
};

// Resolves with the appointment as the API returns it: every place that opens the dialog reads its fields
export const createReceptionBooking = async (payload) => {
    const [body, options] = splitKey(payload);
    const result = await call(() => api.post("/api/appointments/reception-booking", body, options));
    if (result.success) return success(result.data);
    const message = String(result.message ?? "").toLowerCase();
    const known = RECEPTION_ERRORS.find(([text]) => message.includes(text));
    if (known) return failure(known[1], { submitError: known[2] });
    const mapped = toFailure(result, { texts: RECEPTION_TEXTS });
    return mapped.code === BOOKING_ERROR_CODE.GENERIC ? { ...mapped, submitError: RECEPTION_BOOKING_TEXT.SUBMIT_ERROR } : mapped;
};

export const RECEPTION_BOOKING_API = {
    getContext: getReceptionBookingContext,
    getDays: getBookingDays,
    getSlots: getBookingSlots,
    getDayDoctorIds: getBookingDayDoctorIds,
    create: createReceptionBooking,
};
