import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { toast } from "react-toastify";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import BookingDialog from "@/components/reception/BookingDialog";
import { RescheduleDialog } from "@/components/reception/shared";
import { clinicClock } from "@/components/reception/receptionUtils";
import AppointmentPopover from "@/components/schedule/AppointmentPopover";
import { PendingSessionsButton, PendingSessionsList, PickBar } from "@/components/schedule/PendingSessionsBar";
import RoomDayGrid from "@/components/schedule/RoomDayGrid";
import ScheduleToolbar from "@/components/schedule/ScheduleToolbar";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { getBookingDays } from "@/services/bookingService";
import {
    appointmentErrorText,
    clinicToday,
    getAppointmentsInRange,
    getAvailableSlots,
    getDoctorsOnDuty,
    getPendingPlanSessions,
    remindFollowUpAppointment,
} from "@/services/receptionService";
import { addDays, ddmm, hhmm, mondayOf, weekdayIndex } from "@/utils/calendar";
import { dayText } from "@/utils/booking";
import { isUpcomingFollowUp } from "@/utils/checkIn";
import { DASHBOARD_TEXT, FOLLOW_UP_TEXT, SCHEDULE_TEXT as TEXT } from "@/utils/messages";
import {
    dayRows,
    displayStateOf,
    freeCountOfDay,
    freeKeysOf,
    hasWorkingShift,
    isOnGrid,
    roomIdOf,
    roomsOf,
    shiftsOfRoom,
    slotStepOf,
    withAppointment,
} from "@/utils/roomSchedule";
import { RECEPTION_PATIENT_TABS, ROUTES, getReceptionPatientRoute } from "@/utils/routes";
import { cx } from "@/utils/cx";

// "Quản lý lịch hẹn" (spec spec-man-quan-ly-lich-hen): the clinic's working day by room, to find a free time and book or move
// an appointment. Status work (check-in, confirm, queue) stays on its own pages; each appointment only links there.

const READ = { skipErrorPage: true };
const CLOCK_TICK_MS = 60_000;
const FLASH_MS = 2_500;
const TOO_FAR = "too far in advance";
const CRUMBS = [{ label: TEXT.CRUMB }, { label: TEXT.TITLE }];
const MOVABLE = ["late", "notyet", "pending", "confirmed"];

const freeOf = (response) => {
    if (!response) return { state: "past" };
    if (response.aborted) return null;
    if (!response.success) return { state: String(response.message ?? "").toLowerCase().includes(TOO_FAR) ? "notOpen" : "error" };
    const slots = Array.isArray(response.data) ? response.data : [];
    return { state: "ok", keys: freeKeysOf(slots), starts: slots.map((s) => s.slotStart) };
};

// Free times of a plan session on one day, as the booking will check them: its service (a minor surgery service needs that
// kind of room) and the session itself (its length). A service with kinds answers only once a kind is chosen: then the
// session alone, as a general treatment slot.
const sessionSlots = async (session, date, config) => {
    const args = { date, doctorId: session.doctorId, treatmentPlanStageId: session.stageId };
    if (!session.serviceId) return getAvailableSlots(args, config);
    const withService = await getAvailableSlots({ ...args, serviceIds: [session.serviceId] }, config);
    return withService.success || withService.aborted ? withService : getAvailableSlots(args, config);
};

// The longest range the free-days lookup answers in one request (AppointmentConstants.AvailableDaysMaxRange)
const NEAREST_SEARCH_DAYS = 62;

// The first day a plan session can be booked, as the booking will check it (its doctor, service, length, kind of room):
// on or after its planned day when there is one, else the soonest from today. null: none in the bookable window.
const nearestFreeDay = async (session, today, signal) => {
    const range = { from: today, to: addDays(today, NEAREST_SEARCH_DAYS - 1), doctorId: session.doctorId, signal };
    const asSession = { TreatmentPlanStageId: session.stageId };
    let result = session.serviceId ? await getBookingDays({ ...range, services: { ...asSession, ServiceId: [session.serviceId] } }) : null;
    // A service with kinds answers only once a kind is chosen: then the session alone
    if (!result?.success) result = await getBookingDays({ ...range, services: asSession });
    if (!result.success) return { status: "error" };
    const free = result.data.filter((d) => d.freeSlotCount > 0);
    const found = (session.scheduledDate && free.find((d) => d.date >= session.scheduledDate)) || free[0] || null;
    return { status: "ready", date: found?.date ?? null, time: found?.firstSlotStart ?? null };
};

// The whole week of the picked day: appointments, the shift plan of each day, and free general slots of each open day
const loadWeek = async (week, today, config) => {
    const days = Array.from({ length: 7 }, (_, i) => addDays(week, i));
    const [appointments, duty, free] = await Promise.all([
        getAppointmentsInRange({ fromDate: week, toDate: days[6] }, config),
        Promise.all(days.map((d) => getDoctorsOnDuty(d, config))),
        Promise.all(days.map((d) => (d >= today ? getAvailableSlots({ date: d }, config) : null))),
    ]);
    if (appointments.aborted || duty.some((r) => r.aborted) || free.some((r) => r?.aborted)) return null;
    return {
        ok: appointments.success && duty.every((r) => r.success),
        appointments: appointments.success ? appointments.items.filter(isOnGrid) : [],
        duty: Object.fromEntries(days.map((d, i) => [d, duty[i].success && Array.isArray(duty[i].data) ? duty[i].data : []])),
        free: Object.fromEntries(days.map((d, i) => [d, freeOf(free[i])])),
    };
};

const ReceptionSchedule = () => {
    const [clock, setClock] = useState(() => ({ today: clinicToday(), now: clinicClock() }));
    const [day, setDay] = useState(clinicToday);
    const [reload, setReload] = useState(0);
    const [result, setResult] = useState(null);
    const [booking, setBooking] = useState(null);
    const [moving, setMoving] = useState(null);
    const [detail, setDetail] = useState(null);
    const [flashId, setFlashId] = useState(null);
    const flashTimer = useRef(null);
    // "Buổi chờ xếp giờ": the sessions, whether the list is open, the one being given a time and its fitting slots
    const [pending, setPending] = useState({ status: "loading", sessions: [] });
    const [pendingReload, setPendingReload] = useState(0);
    const [pendingOpen, setPendingOpen] = useState(false);
    const [picked, setPicked] = useState(null);
    const [pickFree, setPickFree] = useState(null);

    usePageTitle(TEXT.DOC_TITLE);

    useEffect(() => {
        const timer = setInterval(() => setClock({ today: clinicToday(), now: clinicClock() }), CLOCK_TICK_MS);
        return () => clearInterval(timer);
    }, []);

    const { today, now } = clock;
    const week = mondayOf(day);
    const requestKey = `${week}|${reload}`;

    useEffect(() => {
        const controller = new AbortController();
        loadWeek(week, clinicToday(), { ...READ, signal: controller.signal }).then((loaded) => {
            if (!loaded || controller.signal.aborted) return;
            setClock({ today: clinicToday(), now: clinicClock() });
            setResult({ key: requestKey, ...loaded });
        });
        return () => controller.abort();
    }, [week, requestKey]);

    useEffect(() => {
        const controller = new AbortController();
        getPendingPlanSessions({ ...READ, signal: controller.signal }).then((response) => {
            if (response.aborted || controller.signal.aborted) return;
            setPending(response.success ? { status: "ready", sessions: Array.isArray(response.data) ? response.data : [] } : { status: "error", sessions: [] });
        });
        return () => controller.abort();
    }, [pendingReload]);

    // The picked session's free slots that day, with its own doctor, service and length
    useEffect(() => {
        if (!picked || day < clinicToday()) return undefined;
        const controller = new AbortController();
        sessionSlots(picked, day, { ...READ, signal: controller.signal }).then((response) => {
            if (response.aborted || controller.signal.aborted) return;
            setPickFree({ key: `${picked.stageId}|${day}|${reload}`, keys: response.success ? freeKeysOf(Array.isArray(response.data) ? response.data : []) : null });
        });
        return () => controller.abort();
    }, [picked, day, reload]);

    // The picked session's doctor, each day of the week: how many times fit its service (the day strip shows these instead)
    const [pickWeek, setPickWeek] = useState(null);
    useEffect(() => {
        if (!picked) return undefined;
        const controller = new AbortController();
        const weekDays = Array.from({ length: 7 }, (_, i) => addDays(week, i));
        Promise.all(
            weekDays.map((d) => (d >= clinicToday() ? sessionSlots(picked, d, { ...READ, signal: controller.signal }) : null)),
        ).then((responses) => {
            if (controller.signal.aborted || responses.some((x) => x?.aborted)) return;
            setPickWeek({
                key: `${picked.stageId}|${week}|${reload}`,
                counts: Object.fromEntries(weekDays.map((d, i) => [d, responses[i] ? (responses[i].success ? (Array.isArray(responses[i].data) ? responses[i].data.length : 0) : null) : undefined])),
            });
        });
        return () => controller.abort();
    }, [picked, week, reload]);

    // The picked session's nearest free day: the grid opens there, and the bar offers it while another day is shown
    const [nearest, setNearest] = useState(null);
    useEffect(() => {
        if (!picked) return undefined;
        const controller = new AbortController();
        const key = `${picked.stageId}|${reload}`;
        nearestFreeDay(picked, clinicToday(), controller.signal)
            .then((found) => {
                if (controller.signal.aborted) return;
                setNearest({ key, ...found });
                if (found.date && !nearestShown.current.has(picked.stageId)) {
                    nearestShown.current.add(picked.stageId);
                    setDay(found.date);
                }
            })
            .catch(() => {});
        return () => controller.abort();
    }, [picked, reload]);
    // Each picked session jumps to its nearest free day once; after that the desk moves around freely
    const nearestShown = useRef(new Set());

    // The appointment just booked or moved flashes once it is on the grid
    useEffect(() => {
        if (!flashId || flashTimer.current || !result?.appointments.some((a) => a.id === flashId)) return;
        flashTimer.current = setTimeout(() => {
            flashTimer.current = null;
            setFlashId(null);
        }, FLASH_MS);
    }, [flashId, result]);
    useEffect(() => () => clearTimeout(flashTimer.current), []);

    const current = result?.key === requestKey ? result : null;
    // A reload of the same week keeps the old grid on screen until the new one is in
    const shown = current ?? (result?.key.startsWith(`${week}|`) ? result : null);
    const days = useMemo(() => Array.from({ length: 7 }, (_, i) => addDays(week, i)), [week]);
    const rooms = useMemo(() => roomsOf(shown?.duty ?? {}), [shown]);
    const step = useMemo(() => {
        if (!shown) return 30;
        const starts = Object.values(shown.free).flatMap((f) => f?.starts ?? []);
        const shifts = Object.values(shown.duty).flatMap((list) => list.map((d) => d.shiftStart));
        return slotStepOf([...starts, ...shifts]);
    }, [shown]);
    const duty = useMemo(() => shown?.duty[day] ?? [], [shown, day]);
    const dayAppointments = useMemo(() => (shown?.appointments ?? []).filter((a) => a.appointmentDate === day), [shown, day]);
    const rows = useMemo(() => dayRows(duty, rooms, step), [duty, rooms, step]);
    const free = shown?.free[day] ?? { state: "error" };

    const strip = Object.fromEntries(
        days.map((d) => {
            if (!shown) return [d, null];
            const count = shown.appointments.filter((a) => a.appointmentDate === d).length;
            if (d < today) return [d, { text: TEXT.DAY_COUNT(count) }];
            const f = shown.free[d];
            if (f?.state === "notOpen") return [d, { text: TEXT.NOT_OPEN }];
            if (f?.state !== "ok") return [d, { text: TEXT.UNKNOWN }];
            const dayDuty = shown.duty[d];
            if (!rooms.some((r) => hasWorkingShift(shiftsOfRoom(dayDuty, r.id)))) return [d, { text: TEXT.NO_SHIFT }];
            // A session picked: the free times of its doctor that day, not of the whole clinic
            const mine = picked && pickWeek?.key === `${picked.stageId}|${week}|${reload}` ? pickWeek.counts[d] : undefined;
            if (mine === 0) return [d, { text: TEXT.DAY_FULL, full: true }];
            if (typeof mine === "number") return [d, { text: TEXT.DAY_FREE(mine) }];
            const n = freeCountOfDay(rooms, dayDuty, f.keys);
            return [d, n ? { text: TEXT.DAY_FREE(n) } : { text: TEXT.DAY_FULL, full: true }];
        }),
    );

    const roomName = (a) => rooms.find((r) => r.id === roomIdOf(a, shown?.duty[a.appointmentDate]))?.name ?? a.roomName;

    const openDetail = useRef(null);
    useEffect(() => {
        openDetail.current = detail;
    }, [detail]);
    const closeDetail = useCallback((returnFocus) => {
        const open = openDetail.current;
        setDetail(null);
        if (open && returnFocus) open.anchor.focus();
    }, []);

    const actionsOf = (a, state) => {
        const list = [];
        if (state === "late" || state === "notyet") {
            // Check-in takes only confirmed appointments; one still waiting to be confirmed goes to the confirm page first
            list.push(
                a.status === "PENDING"
                    ? { label: TEXT.OPEN_CONFIRM, to: withAppointment(ROUTES.RECEPTION_APPOINTMENTS, a.id), primary: true }
                    : { label: TEXT.OPEN_CHECK_IN, to: withAppointment(ROUTES.RECEPTION_CHECK_IN, a.id), primary: true },
            );
        }
        if (state === "checkedin" || state === "serving") list.push({ label: TEXT.OPEN_QUEUE, to: withAppointment(ROUTES.RECEPTION_QUEUE, a.id), primary: true });
        if (state === "pending") list.push({ label: TEXT.OPEN_CONFIRM, to: withAppointment(ROUTES.RECEPTION_APPOINTMENTS, a.id), primary: true });
        // The confirm page lists only today and later, so a past day still open is settled from the patient's appointments
        if (state === "open") list.push({ label: TEXT.OPEN_CLOSE_OUT, to: getReceptionPatientRoute(a.patientId, RECEPTION_PATIENT_TABS.APPOINTMENTS), primary: true });
        if (isUpcomingFollowUp(a)) {
            list.push({
                label: DASHBOARD_TEXT.ACT_REMIND_FOLLOW_UP,
                onClick: async () => {
                    const response = await remindFollowUpAppointment(a.id);
                    if (response.success) toast.success(FOLLOW_UP_TEXT.REMINDED, { role: "status" });
                    else toast.error(appointmentErrorText(response, FOLLOW_UP_TEXT.GENERIC_ERROR));
                },
            });
        }
        if (MOVABLE.includes(state)) {
            list.push({
                label: TEXT.RESCHEDULE,
                onClick: () => {
                    setDetail(null);
                    setMoving(a);
                },
            });
        }
        if (a.planSession) list.push({ label: TEXT.TREATMENT_PLAN, to: getReceptionPatientRoute(a.patientId, RECEPTION_PATIENT_TABS.PLANS) });
        else if (state !== "open") list.push({ label: TEXT.PATIENT_RECORD, to: getReceptionPatientRoute(a.patientId) });
        return list;
    };

    const showOn = (saved) => {
        flashTimer.current && clearTimeout(flashTimer.current);
        flashTimer.current = null;
        setFlashId(saved.id ?? null);
        if (saved.appointmentDate) setDay(saved.appointmentDate);
        setReload((n) => n + 1);
    };

    const detailState = detail && displayStateOf(detail.appointment, today, now);

    // The picked session on the grid: its doctor, its kind of room and the slots it fits (none on a past day, none while loading)
    const pickLoaded = picked && pickFree?.key === `${picked.stageId}|${day}|${reload}`;
    const pick = picked
        ? { doctorId: picked.doctorId, roomType: picked.requiredRoomType, keys: day < today ? new Set() : pickLoaded ? pickFree.keys : new Set() }
        : null;
    // No shift of the session's doctor in its kind of room the whole week: the doctor may not do this service at all,
    // which only the planning doctor can change (the front desk cannot give the session to someone else)
    const pickNoRoomThisWeek =
        picked && shown && !Object.values(shown.duty).some((list) => list.some((d) => d.doctorId === picked.doctorId && d.roomType === picked.requiredRoomType && d.status !== "OnLeave"));
    const nearestNow = picked && nearest?.key === `${picked.stageId}|${reload}` ? nearest : null;
    const pickMessage = !picked
        ? null
        : !nearestNow
          ? TEXT.PICK_FINDING
          : nearestNow.status === "ready" && !nearestNow.date
            ? TEXT.PICK_NO_FREE_AHEAD(picked.doctorName)
            : nearestNow.date && nearestNow.date !== day
              ? TEXT.PICK_NEAREST(dayText(nearestNow.date, true), nearestNow.time ? hhmm(nearestNow.time) : null)
              : pickNoRoomThisWeek
          ? TEXT.PICK_NO_ROOM_WEEK(picked.doctorName)
          : day < today || (pickLoaded && pickFree.keys?.size === 0)
            ? TEXT.PICK_NONE
            : null;

    const pickAction = nearestNow?.date && nearestNow.date !== day ? { label: TEXT.PICK_GO_NEAREST, onClick: () => setDay(nearestNow.date) } : null;

    const pickSession = (session) => {
        setDetail(null);
        // Picked again: it jumps to its nearest free day again
        if (session) nearestShown.current.delete(session.stageId);
        setPicked(session);
        // The list folds away so the day strip and the grid are in view
        if (session) setPendingOpen(false);
        // Open the planned day when it is ahead, otherwise today
        if (session) setDay(session.scheduledDate && session.scheduledDate >= today ? session.scheduledDate : today);
    };

    // From "Xếp lịch" on the follow-ups page (?session=stageId): that session starts picked, the list open
    const sessionFromUrl = useRef(new URLSearchParams(window.location.search).get("session"));
    useEffect(() => {
        if (!sessionFromUrl.current || pending.status !== "ready") return;
        const session = pending.sessions.find((item) => String(item.stageId) === sessionFromUrl.current);
        sessionFromUrl.current = null;
        if (!session) return;
        setPendingOpen(true);
        pickSession(session);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [pending]);

    return (
        <div className="app-content min-h-full space-y-4">
            <div className="flex flex-wrap items-end gap-3">
                <div className="min-w-64 flex-1">
                    <Breadcrumb items={CRUMBS} className="mb-2" />
                    <h1 className="page-title">{TEXT.TITLE}</h1>
                </div>
                <button type="button" className="btn btn-primary" onClick={() => setBooking({ date: day >= today ? day : today })}>
                    {TEXT.BOOK}
                </button>
            </div>

            <ScheduleToolbar
                day={day}
                today={today}
                days={{ week: days, prev: addDays(day, -1), next: addDays(day, 1) }}
                strip={strip}
                dayCount={dayAppointments.length}
                onChange={(next) => {
                    setDetail(null);
                    setDay(next);
                }}
                actions={
                    <PendingSessionsButton
                        count={pending.status === "ready" ? pending.sessions.length : null}
                        open={pendingOpen}
                        onToggle={() => setPendingOpen((open) => !open)}
                    />
                }
            >
                {pendingOpen && (
                    <PendingSessionsList
                        status={pending.status}
                        sessions={pending.sessions}
                        pickedId={picked?.stageId ?? null}
                        onPick={pickSession}
                        onRetry={() => setPendingReload((n) => n + 1)}
                    />
                )}
            </ScheduleToolbar>

            {picked && <PickBar session={picked} message={pickMessage} action={pickAction} onClear={() => setPicked(null)} />}

            {current && !current.ok && (
                <div role="alert" className="alert alert-danger flex flex-wrap items-center gap-3">
                    <span className="flex-1">{TEXT.LOAD_ERROR}</span>
                    <button type="button" className="btn btn-secondary h-9" onClick={() => setReload((n) => n + 1)}>
                        {TEXT.RETRY}
                    </button>
                </div>
            )}

            <section
                className={cx("overflow-hidden rounded-xl border border-border bg-canvas", !current && "opacity-60")}
                aria-busy={!current ? "true" : undefined}
            >
                {!shown || rows.length === 0 ? (
                    <p className="px-6 py-10 text-center text-body-sm text-muted">{shown ? TEXT.EMPTY_DAY : TEXT.LOADING}</p>
                ) : (
                    <RoomDayGrid
                        rooms={rooms}
                        rows={rows}
                        step={step}
                        day={day}
                        today={today}
                        now={now}
                        duty={duty}
                        appointments={dayAppointments}
                        free={free}
                        pick={pick}
                        flashId={flashId}
                        onOpen={(appointment, anchor) => setDetail((open) => (open?.appointment.id === appointment.id ? null : { appointment, anchor }))}
                        onFree={({ shift, time }) =>
                            setBooking({
                                date: day,
                                slotStart: `${time}:00`,
                                doctorId: shift.doctorId,
                                ...(picked && {
                                    stageId: picked.stageId,
                                    patient: { id: picked.patientId, fullName: picked.patientName, patientCode: picked.patientCode, phoneNumber: picked.patientPhoneNumber },
                                }),
                            })
                        }
                    />
                )}
            </section>

            {detail && (
                <AppointmentPopover
                    appointment={detail.appointment}
                    anchor={detail.anchor}
                    state={detailState}
                    roomName={roomName(detail.appointment)}
                    actions={actionsOf(detail.appointment, detailState)}
                    onClose={closeDetail}
                />
            )}

            {booking && (
                <BookingDialog
                    patient={booking.patient ?? null}
                    initial={booking}
                    onClose={() => setBooking(null)}
                    onBooked={(a) => {
                        const when = `${TEXT.WEEKDAYS_SHORT[weekdayIndex(a.appointmentDate)]} ${ddmm(a.appointmentDate)}`;
                        // The booking answer has no room yet: it is the room of the doctor's shift at that time
                        toast.success(TEXT.BOOKED(a.patientName, when, hhmm(a.timeSlotStart), roomName(a)), { role: "status" });
                        // A session that now has its time leaves "Buổi chờ xếp giờ"
                        if (a.planSession || booking.stageId) {
                            setPicked(null);
                            setPendingReload((n) => n + 1);
                        }
                        setBooking(null);
                        showOn(a);
                    }}
                />
            )}

            {moving && (
                <RescheduleDialog
                    appointment={moving}
                    onClose={() => setMoving(null)}
                    onDone={(saved) => {
                        setMoving(null);
                        showOn({ ...saved, id: saved.id ?? moving.id });
                    }}
                />
            )}
        </div>
    );
};

export default ReceptionSchedule;
