import { useEffect, useLayoutEffect, useReducer, useRef, useState } from "react";
import { BOOKING_IDS, addDaysToDate, buildBookingPayload, dayId, getEarliest, getPendingSelection, getRange, slotId, weekBounds } from "@/utils/booking";
import { getClinicToday } from "@/utils/format";
import { BOOKING_ERROR_CODE, BOOKING_TEXT } from "@/utils/messages";
import { bookingReducer, createInitialState, rangeKeyOf, serviceKeyOf, slotsKeyOf } from "./bookingReducer";

// A random id for one booking attempt (randomUUID needs a secure page: localhost or https)
const newAttemptKey = () =>
    globalThis.crypto?.randomUUID?.() ?? `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}-${Math.random().toString(36).slice(2)}`;

const ABORT = "AbortError";

const failedResult = { success: false, code: null, data: null };

const isUsable = (element) => element && !element.disabled && element.getAttribute("aria-disabled") !== "true";

const parseServices = (serviceKey) => (serviceKey ? JSON.parse(serviceKey) : null);

// initial: { day, slot, doctorId } picked before the form opens
// embedded: { onBooked, onPatientGone } when the form sits in a staff dialog instead of its own page
const useBookingForm = ({ api, guest = null, initial = null, embedded = null }) => {
    const [state, dispatch] = useReducer(bookingReducer, null, () => createInitialState(getClinicToday(), { preset: initial, embedded: Boolean(embedded) }));
    const handledFocus = useRef(0);
    const interimFocus = useRef({ seq: 0, element: null });
    const sending = useRef(false);
    // Key of the booking attempt: the same details sent again (a retry after a lost answer) keep the key, so the server
    // answers with the booking it already made; other details, or a booking made, start a new attempt
    const attempt = useRef({ details: null, key: null });
    const calls = useRef(api);

    const rangeKey = rangeKeyOf(state);
    const slotsKey = slotsKeyOf(state);
    const serviceKey = serviceKeyOf(state);
    const unfinished = state.context?.unfinished ?? null;
    const blocked = state.blockedByServer || Boolean(unfinished);
    const loadEnabled = state.page.status === "ready" && !blocked && !state.done;
    const rangeBusy = loadEnabled && state.range.key !== rangeKey;
    const slotsBusy = loadEnabled && Boolean(slotsKey) && state.slots.key !== slotsKey;
    const busy = rangeBusy || slotsBusy;
    const today = state.today;

    useEffect(() => {
        const controller = new AbortController();
        calls.current.getContext({ signal: controller.signal }).then(
            (result) => dispatch({ type: "CONTEXT_LOADED", result }),
            (error) => error?.name !== ABORT && dispatch({ type: "CONTEXT_LOADED", result: failedResult })
        );
        return () => controller.abort();
    }, [state.contextVersion]);

    useEffect(() => {
        if (!loadEnabled) return undefined;
        const controller = new AbortController();
        const requestedAt = Date.now();
        const { from, to } = getRange(today);
        calls.current.getDays({ from, to, doctorId: state.doctorId, services: parseServices(serviceKey), signal: controller.signal }).then(
            (result) => dispatch({ type: "RANGE_LOADED", key: rangeKey, result, requestedAt }),
            (error) => error?.name !== ABORT && dispatch({ type: "RANGE_LOADED", key: rangeKey, result: failedResult, requestedAt })
        );
        return () => controller.abort();
    }, [loadEnabled, rangeKey, today, state.doctorId, serviceKey]);

    useEffect(() => {
        if (!loadEnabled || !slotsKey) return undefined;
        const controller = new AbortController();
        calls.current.getSlots({ date: state.day, doctorId: state.doctorId, services: parseServices(serviceKey), signal: controller.signal }).then(
            (result) => dispatch({ type: "SLOTS_LOADED", key: slotsKey, result }),
            (error) => error?.name !== ABORT && dispatch({ type: "SLOTS_LOADED", key: slotsKey, result: failedResult })
        );
        return () => controller.abort();
    }, [loadEnabled, slotsKey, state.day, state.doctorId, serviceKey]);

    // Doctors with a free slot on the chosen day: the doctor list follows the day as the days follow the doctor
    const [dayDoctors, setDayDoctors] = useState({ key: null, ids: null });
    const dayDoctorsKey = loadEnabled && state.day ? `${state.day}|${serviceKey}` : null;
    useEffect(() => {
        if (!dayDoctorsKey || !calls.current.getDayDoctorIds) return undefined;
        const controller = new AbortController();
        calls.current.getDayDoctorIds({ date: state.day, services: parseServices(serviceKey), signal: controller.signal }).then(
            (result) => setDayDoctors({ key: dayDoctorsKey, ids: result.success ? new Set(result.data) : null }),
            (error) => error?.name !== ABORT && setDayDoctors({ key: dayDoctorsKey, ids: null })
        );
        return () => controller.abort();
    }, [dayDoctorsKey, state.day, serviceKey]);
    // null = every doctor (no day yet, still loading, or the lookup failed)
    const dayDoctorIds = dayDoctors.key === dayDoctorsKey ? dayDoctors.ids : null;

    useLayoutEffect(() => {
        const request = state.focusRequest;
        if (!request || handledFocus.current === request.seq) return;
        const waiting =
            (request.waitFor === "slots" && slotsBusy) ||
            (request.waitFor === "range" && rangeBusy) ||
            (request.waitFor === "ready" && (state.page.status === "loading" || rangeBusy));
        if (waiting) {
            if (request.interim && interimFocus.current.seq !== request.seq) {
                const element = document.getElementById(request.interim);
                if (isUsable(element)) element.focus();
                interimFocus.current = { seq: request.seq, element: isUsable(element) ? element : null };
            }
            return;
        }
        handledFocus.current = request.seq;
        const held = interimFocus.current.seq === request.seq ? interimFocus.current.element : null;
        const moved = held && document.activeElement !== held && document.activeElement !== document.body;
        if (moved) return;
        const target = request.targets.map((id) => document.getElementById(id)).find(isUsable);
        target?.focus();
    });

    const services = state.context?.services ?? [];
    const earliest = getEarliest(today, state.range.days);

    const submit = async () => {
        if (sending.current || state.submitting || (state.day && busy)) return;
        const pending = getPendingSelection(services, state.items, state.pickService, state.pickVariant);
        // No service picked books the general exam only, which every appointment has
        const serviceError = pending ? BOOKING_TEXT.SERVICE_PENDING(pending) : null;
        const slotError = state.slot ? null : BOOKING_TEXT.SLOT_REQUIRED;
        const guestField = guest ? guest.validate() : null;
        // The patient (or guest) books online and must say why; the front desk books for them in a dialog (embedded)
        const noteError = !embedded && !state.note.trim() ? BOOKING_TEXT.REASON_REQUIRED : null;
        if (serviceError || slotError || guestField || noteError) {
            const firstSlot = state.slots.key === slotsKey ? state.slots.data?.[0] : null;
            let focus = [BOOKING_IDS.NOTE];
            if (pending) focus = [BOOKING_IDS.ADD_SERVICE, BOOKING_IDS.VARIANT, BOOKING_IDS.SERVICE];
            else if (slotError) focus = [firstSlot ? slotId(firstSlot.slotStart) : BOOKING_IDS.SUBMIT, BOOKING_IDS.SUBMIT];
            if (guestField) focus = [guestField];
            dispatch({ type: "VALIDATE", serviceError, slotError, noteError, focus });
            return;
        }
        const snapshot = { day: state.day, slot: state.slot, doctorId: state.doctorId };
        sending.current = true;
        dispatch({ type: "SUBMIT_START" });
        const payload = buildBookingPayload({ items: state.items, services, date: state.day, slotStart: state.slot, doctorId: state.doctorId, note: state.note });
        const body = guest ? { ...payload, ...guest.payload() } : payload;
        const details = JSON.stringify(body);
        if (attempt.current.details !== details) attempt.current = { details, key: newAttemptKey() };
        const result = await calls.current.create({ ...body, idempotencyKey: attempt.current.key }).catch(() => failedResult);
        if (result.success) attempt.current = { details: null, key: null };
        sending.current = false;
        dispatch({ type: "SUBMIT_DONE", result, today: getClinicToday(), snapshot });
        if (result.success) {
            if (embedded) embedded.onBooked?.(result.data);
            else window.scrollTo(0, 0);
            return;
        }
        if (embedded && result.code === BOOKING_ERROR_CODE.PROFILE_NOT_FOUND) embedded.onPatientGone?.();
        const servicesGone = result.code === BOOKING_ERROR_CODE.VARIANT_INACTIVE;
        // In a dialog an unfinished appointment is only an error line, there is no blocked screen to fill
        if (!servicesGone && (embedded || result.code !== BOOKING_ERROR_CODE.HAS_UNFINISHED)) return;
        const context = await calls.current.getContext().catch(() => failedResult);
        if (servicesGone) {
            if (context.success) dispatch({ type: "SERVICES_RELOADED", services: context.data.services });
            return;
        }
        dispatch({ type: "BLOCKED_LOADED", unfinished: context.success ? context.data.unfinished : null });
    };

    const goWeek = (weekStart, focus) => dispatch({ type: "GO_WEEK", weekStart, focus });
    const bounds = weekBounds(today);

    const actions = {
        retryContext: () => dispatch({ type: "RETRY_CONTEXT", today: getClinicToday() }),
        pickService: (serviceId) => dispatch({ type: "PICK_SERVICE", serviceId }),
        pickVariant: (variant) => dispatch({ type: "PICK_VARIANT", variant }),
        addService: () => dispatch({ type: "ADD_SERVICE" }),
        removeService: (item) => dispatch({ type: "REMOVE_SERVICE", item }),
        changeNote: (value) => dispatch({ type: "NOTE", value }),
        changeDoctor: (doctorId) => dispatch({ type: "DOCTOR", doctorId, today: getClinicToday() }),
        allDoctors: () => dispatch({ type: "ALL_DOCTORS", today: getClinicToday() }),
        toggleCalendar: () => dispatch({ type: "TOGGLE_CALENDAR" }),
        changeMonth: (step) =>
            dispatch({
                type: "CALENDAR_MONTH",
                step,
                focus: step < 0 ? [BOOKING_IDS.MONTH_UP, BOOKING_IDS.MONTH_DOWN] : [BOOKING_IDS.MONTH_DOWN, BOOKING_IDS.MONTH_UP],
            }),
        closeCalendar: (returnFocus) => dispatch({ type: "CLOSE_CALENDAR", returnFocus }),
        pickWeek: (weekStart) => goWeek(weekStart, [BOOKING_IDS.WEEK_BUTTON]),
        prevWeek: () => goWeek(addDaysToDate(state.weekStart, -7), [BOOKING_IDS.PREV_WEEK, BOOKING_IDS.THIS_WEEK]),
        thisWeek: () => goWeek(bounds.first, [BOOKING_IDS.THIS_WEEK]),
        nextWeek: () => goWeek(addDaysToDate(state.weekStart, 7), [BOOKING_IDS.NEXT_WEEK, BOOKING_IDS.PREV_WEEK]),
        selectDay: (date) => dispatch({ type: "SELECT_DAY", date }),
        selectSlot: (slot) => dispatch({ type: "SELECT_SLOT", slot }),
        pickEarliest: () => !rangeBusy && dispatch({ type: "PICK_EARLIEST" }),
        refresh: () => dispatch({ type: "RELOAD", kind: "refresh", today: getClinicToday(), focus: null }),
        retryDays: () => dispatch({ type: "RELOAD", kind: "retry", today: getClinicToday(), focus: [dayId(state.day), BOOKING_IDS.WEEK_BUTTON, BOOKING_IDS.STATE_TITLE], waitFor: "ready", interim: BOOKING_IDS.PAGE_TITLE }),
        retrySlots: () => dispatch({ type: "RELOAD", kind: "retry", today: getClinicToday(), focus: [BOOKING_IDS.SLOTS] }),
        submit,
    };

    return { state, actions, services, earliest, unfinished, blocked, bounds, rangeBusy, slotsBusy, busy, slotsKey, dayDoctorIds };
};

export default useBookingForm;
