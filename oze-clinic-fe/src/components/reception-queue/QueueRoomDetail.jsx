import { useState } from "react";
import { Link } from "react-router-dom";
import DutyBadge from "./DutyBadge";
import CalledAheadIcon from "@/components/examination/CalledAheadIcon";
import { OverrunBadge } from "@/components/examination/VisitTime";
import { examMinutes, useClinicMinute, visitMinutesLeft } from "@/utils/visitTime";
import { PRIORITY_BADGE, PRIORITY_LABEL, clockOf } from "@/components/reception/receptionUtils";
import { NO_DOCTOR_KEY, isWaitingRow, isWithStaffRow, needsDecision } from "@/utils/queueBoard";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";
import { cx } from "@/utils/cx";

// One column template for the header and every row, so the columns line up: Thứ tự, Số, Bệnh nhân, Trạng thái,
// Ưu tiên, Check-in, Thao tác. Fixed widths except the patient; below the container breakpoint a row is a card.
const numberText = (n) => String(n).padStart(2, "0");

const COLS = "@2xl:grid-cols-[56px_44px_minmax(0,1fr)_140px_104px_56px_124px]";

// A badge that never grows past its cell: the text is cut with "…" and shown whole in the tooltip
const CellBadge = ({ tone, children }) => (
    <span className={cx("badge max-w-full", tone)} title={typeof children === "string" ? children : undefined}>
        <span className="truncate">{children}</span>
    </span>
);

// Priority badge of a row; the reason is under it on one line, whole in the tooltip
const PriorityCell = ({ row }) =>
    row.priority > 0 ? (
        <>
            <span className={cx("badge max-w-full", PRIORITY_BADGE[row.priority])} title={row.priorityReason ? TEXT.PRIORITY_REASON_TITLE(row.priorityReason) : undefined}>
                <span className="truncate">{PRIORITY_LABEL[row.priority]}</span>
            </span>
            {row.priorityReason && (
                <small className="mt-1 block truncate text-caption text-body" title={TEXT.PRIORITY_REASON_TITLE(row.priorityReason)}>
                    {row.priorityReason}
                </small>
            )}
        </>
    ) : (
        <span className="badge badge-neutral">{TEXT.PRIORITY_NONE}</span>
    );

// Minutes in the room so far, once the patient has been marked present (null before)
const roomMinutes = (row) => (row.clockStarted ? examMinutes(row.elapsedSeconds, row.runningSince) : null);

// Minutes left of the time held for the patient being examined (negative once over, null for a walk-in)
const rowMinutesLeft = (row, now) => visitMinutesLeft({ ...row, started: row.clockStarted }, now);

// The patient(s) with the staff now (called, present or being served), with their state
const CurrentPatients = ({ rows, tab, highlightId, now }) =>
    rows.length ? (
        rows.map((r) => (
            <span key={r.key} data-appointment-row={r.appointmentId} className={cx("flex flex-wrap items-center gap-2", highlightId === r.appointmentId && "rounded ring-2 ring-warning-solid")}>
                {r.number != null && <span className="num font-semibold text-muted">{numberText(r.number)}</span>}
                <b className="text-body text-ink">{r.patientName}</b>
                <CalledAheadIcon numbers={r.calledAheadOf} />
                {r.state === "serving" && <span className="badge badge-info">{TEXT.SERVING[tab]}</span>}
                {r.state === "called" && <span className="badge badge-warning">{TEXT.CALLED}</span>}
                {r.state === "attended" && <span className="badge badge-success">{TEXT.ATTENDED}</span>}
                {roomMinutes(r) !== null && <span className="num text-body-sm text-body">{TEXT.ROOM_TIME[tab](roomMinutes(r))}</span>}
                {r.state === "serving" && <OverrunBadge left={rowMinutesLeft(r, now)} />}
            </span>
        ))
    ) : (
        <span className="text-placeholder">—</span>
    );

// One row per patient: an imaging visit has one entry per order, the room shows the patient once
const onePerVisit = (rows) => rows.filter((r, i) => r.appointmentId == null || rows.findIndex((x) => x.appointmentId === r.appointmentId) === i);

// "Ưu tiên" and "Chuyển phòng" of a row still waiting
const RowActions = ({ row, canMove, onMove, canPriority, onPriority }) => (
    <>
        {canPriority(row) && (
            <button type="button" className="btn btn-secondary h-9 px-3" aria-label={TEXT.PRIORITY_CHANGE_FOR(row.patientName)} onClick={() => onPriority(row)}>
                {TEXT.PRIORITY_CHANGE}
            </button>
        )}
        {canMove(row) && (
            <button type="button" className="btn btn-secondary h-9 border-primary px-3 text-primary hover:bg-primary-softer" aria-label={TEXT.MOVE_FOR(row.patientName)} onClick={() => onMove(row)}>
                {TEXT.MOVE}
            </button>
        )}
    </>
);


// The queue of one doctor: alerts, the patient with the doctor now, then one aligned table of the waiting list
const DoctorQueue = ({ room, rows, hit, highlightId, canMove, onMove, onMoveAll, canPriority, onPriority, bookedLater }) => {
    const booked = bookedLater(room);
    // With the staff now (called, present, being served): the room's current patient, not part of the waiting list
    const current = onePerVisit(rows.filter(isWithStaffRow));
    const serving = current.find((r) => r.state === "serving");
    // In line for the room (WAITING / SKIPPED) and, last, patients of the room away at imaging (PAUSED)
    const inLine = onePerVisit(rows.filter(isWaitingRow));
    const waiting = [...inLine, ...rows.filter((r) => r.state === "paused")];
    const movable = waiting.filter(canMove);
    const alert = room.ended && (inLine.length > 0 || booked);
    // BR-SCH-12: the visit in the room is over its time held (visitMinutesLeft); nothing is ended or moved on its own
    const now = useClinicMinute();
    const left = serving?.slotEnd ? rowMinutesLeft(serving, now) : null;
    const overrun = !room.ended && left !== null && left < 0 ? -left : 0;

    return (
        <>
            {alert && (
                <div role="alert" className="flex flex-wrap items-center gap-3 bg-danger-soft px-5.5 py-3 font-medium text-danger">
                    <span className="min-w-60 flex-1">
                        <b>{TEXT.ENDED_ALERT(room.staff, room.name, room.endAt)}</b> {inLine.length > 0 && TEXT.ENDED_WAITING} {booked && TEXT.ENDED_BOOKED}
                    </span>
                    {movable.length > 0 && (
                        <button type="button" className="btn btn-danger h-9 px-3" onClick={() => onMoveAll(movable, room)}>
                            {TEXT.MOVE_ALL}
                        </button>
                    )}
                    {booked && (
                        <Link to={ROUTES.RECEPTION_CHECK_IN} state={{ doctor: String(room.doctorId) }} className="btn btn-secondary h-9 px-3">
                            {TEXT.RESCHEDULE}
                        </Link>
                    )}
                </div>
            )}

            {overrun > 0 && (
                <div role="alert" className="flex flex-wrap items-center gap-3 bg-danger-soft px-5.5 py-3 font-medium text-danger">
                    <span className="min-w-60 flex-1">
                        <b>{TEXT.OVERRUN_ALERT(room.staff, room.name, overrun)}</b> {inLine.length > 0 && TEXT.OVERRUN_WAITING(inLine.length)}
                    </span>
                    {movable.length > 0 && (
                        <button type="button" className="btn btn-secondary h-9 px-3" onClick={() => onMoveAll(movable, room, "")}>
                            {TEXT.MOVE_ALL}
                        </button>
                    )}
                </div>
            )}

            {room.key !== NO_DOCTOR_KEY && (
                <div className="border-b border-border bg-primary-softer px-5.5 py-3.5">
                    <small className="block text-body-sm text-muted">{TEXT.CHAIR_CURRENT}</small>
                    <CurrentPatients rows={current} tab={room.tab} highlightId={highlightId} now={now} />
                </div>
            )}

            <div aria-hidden="true" className={cx("hidden gap-x-2.5 border-b border-border bg-surface-tint px-4 py-2.5 text-body-sm font-medium text-muted @2xl:grid", COLS)}>
                {TEXT.ROOM_COLUMNS.map((c, i) => (
                    <span key={c} className={cx("whitespace-nowrap", i === TEXT.ROOM_COLUMNS.length - 1 && "text-center")}>
                        {c}
                    </span>
                ))}
            </div>

            {waiting.length ? (
                <ol>
                    {waiting.map((r, i) => {
                        const decide = needsDecision(r);
                        const paused = r.state === "paused";
                        return (
                            <li
                                key={r.key}
                                data-appointment-row={r.appointmentId}
                                className={cx(
                                    "grid grid-cols-[32px_minmax(0,1fr)] items-center gap-x-2.5 gap-y-2 border-t border-border px-4 py-3.5 first:border-t-0 @2xl:min-h-18",
                                    COLS,
                                    paused && "opacity-60",
                                    hit(r) && "bg-warning-soft",
                                    highlightId === r.appointmentId && "bg-warning-soft ring-2 ring-inset ring-warning-solid",
                                )}
                            >
                                <span className="num text-heading-3 font-bold text-ink" aria-label={paused ? undefined : `${TEXT.ROOM_COLUMNS[0]} ${i + 1}`}>
                                    {paused ? "" : i + 1}
                                </span>
                                <span className="@max-2xl:hidden">
                                    {r.number != null && <span className="num inline-grid h-7 min-w-9 place-items-center rounded-lg bg-surface-muted px-1.5 font-semibold text-ink">{String(r.number).padStart(2, "0")}</span>}
                                </span>
                                <span className="min-w-0">
                                    <b className="flex flex-wrap items-center gap-1.5 text-body font-semibold text-ink">
                                        {r.patientName}
                                        <CalledAheadIcon numbers={r.calledAheadOf} />
                                        {r.number != null && <span className="num ml-1.5 font-normal text-muted @2xl:hidden">· {String(r.number).padStart(2, "0")}</span>}
                                    </b>
                                    <small className="block text-body-sm text-muted">{r.patientCode}</small>
                                    {r.allergies.length > 0 && <span className="badge badge-danger mt-1 flex w-fit whitespace-normal">{TEXT.ALLERGY(r.allergies)}</span>}
                                </span>
                                <span className="flex min-w-0 flex-wrap gap-1.5 @2xl:flex-col @2xl:items-start @max-2xl:col-start-2">
                                    {paused && <CellBadge tone="badge-neutral">{TEXT.AT_IMAGING}</CellBadge>}
                                    {paused && roomMinutes(r) !== null && <small className="num text-body-sm text-muted">{TEXT.EXAMINED_SO_FAR(roomMinutes(r))}</small>}
                                    {r.state === "waiting" && <CellBadge tone="badge-neutral">{TEXT.WAITING}</CellBadge>}
                                    {decide ? <CellBadge tone="badge-danger">{TEXT.ABSENT_MANY(r.skips)}</CellBadge> : r.absent && <CellBadge tone="badge-danger">{TEXT.ABSENT}</CellBadge>}
                                </span>
                                <span className="min-w-0 @max-2xl:col-start-2">
                                    <PriorityCell row={r} />
                                </span>
                                <span className="num text-ink @max-2xl:col-start-2">{clockOf(r.checkInAt)}</span>
                                <span className="flex flex-wrap gap-2 @2xl:flex-col @2xl:items-stretch @max-2xl:col-start-2">
                                    <RowActions row={r} canMove={canMove} onMove={onMove} canPriority={canPriority} onPriority={onPriority} />
                                </span>
                            </li>
                        );
                    })}
                </ol>
            ) : (
                <p className="px-5.5 py-8 text-center text-body-sm text-muted">{TEXT.EMPTY}</p>
            )}
        </>
    );
};

// The waiting patients of a doctor (WAITING / SKIPPED), one row per visit: the number shown on the tab and in the header
const waitingCount = (rows) => onePerVisit(rows.filter(isWaitingRow)).length;

// A room worked by one doctor (or a room of imaging / minor surgery)
const SingleRoomDetail = ({ room, rows, footer, ...rest }) => (
    <section aria-labelledby="queue-room-title" aria-live="polite" className="@container overflow-hidden rounded-2xl border border-primary bg-canvas lg:sticky lg:top-22 lg:mt-7.5">
        <div className="flex flex-wrap items-center gap-3 border-b border-border px-5.5 py-4.5">
            <h2 id="queue-room-title" className="flex-1 font-heading text-heading-3 text-ink">
                {room.name ?? TEXT.NO_ROOM}
            </h2>
            {room.staff && <span className="font-semibold text-ink">{room.staff}</span>}
            {room.substituteFor && <span className="text-body-sm text-muted">{TEXT.SUBSTITUTE_FOR(room.substituteFor)}</span>}
            <DutyBadge duty={room.duty} />
            <span className="num font-semibold text-ink">{TEXT.ROOM_WAITING_TOTAL(waitingCount(rows))}</span>
        </div>
        <DoctorQueue room={room} rows={rows} {...rest} />
        {footer}
    </section>
);

// A room worked by several doctors at the same time: one tab per doctor (with the number waiting for that doctor);
// the tab shows that doctor's queue exactly like a room with one doctor. A search hit opens the tab it is in.
const DoctorTabsDetail = ({ room, rows, footer, ...rest }) => {
    const rowsOf = (member) => rows.filter((r) => r.roomKey === member.key);
    const [picked, setPicked] = useState(null);
    const hitMember = room.members.find((m) => rowsOf(m).some((r) => r.appointmentId === rest.highlightId || rest.hit(r)));
    const active = room.members.find((m) => m.key === picked) ?? hitMember ?? room.members[0];
    const total = waitingCount(rows);
    const now = useClinicMinute();
    // Red dot on a tab: the doctor's shift ended with patients still waiting, or the visit in the room ran over its time
    const needsAttention = (m) => {
        const mine = rowsOf(m);
        const serving = mine.find((r) => r.state === "serving");
        const over = !m.ended && serving?.slotEnd && rowMinutesLeft(serving, now) < 0;
        return (m.ended && waitingCount(mine) > 0) || Boolean(over);
    };
    const onKey = (event) => {
        const i = room.members.indexOf(active);
        const step = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
        if (!step) return;
        event.preventDefault();
        const next = room.members[(i + step + room.members.length) % room.members.length];
        setPicked(next.key);
        document.getElementById(`queue-doctor-tab-${next.key}`)?.focus();
    };

    return (
        <section aria-labelledby="queue-room-title" aria-live="polite" className="@container overflow-hidden rounded-2xl border border-primary bg-canvas lg:sticky lg:top-22 lg:mt-7.5">
            <div className="flex flex-wrap items-center gap-3 border-b border-border px-5.5 py-4.5">
                <h2 id="queue-room-title" className="flex-1 font-heading text-heading-3 text-ink">
                    {room.name ?? TEXT.NO_ROOM}
                </h2>
                <span className="text-body-sm text-muted">{TEXT.ROOM_DOCTORS(room.members.length)}</span>
                <span className="num font-semibold text-ink">{TEXT.ROOM_WAITING_TOTAL(total)}</span>
            </div>
            <div role="tablist" aria-label={TEXT.DOCTOR_TABS} className="flex gap-1 overflow-x-auto border-b border-border bg-surface-tint px-3 pt-2" onKeyDown={onKey}>
                {room.members.map((m) => {
                    const selected = m.key === active.key;
                    const waiting = waitingCount(rowsOf(m));
                    const warn = needsAttention(m);
                    return (
                        <button
                            key={m.key}
                            id={`queue-doctor-tab-${m.key}`}
                            type="button"
                            role="tab"
                            aria-selected={selected}
                            aria-controls="queue-doctor-panel"
                            tabIndex={selected ? 0 : -1}
                            onClick={() => setPicked(m.key)}
                            className={cx(
                                "-mb-px flex shrink-0 items-center gap-2 rounded-t-lg border border-b-0 px-4 py-2.5 text-body-sm font-semibold",
                                selected ? "border-border bg-canvas text-primary" : "border-transparent text-muted hover:text-ink",
                            )}
                        >
                            {warn && <span role="img" aria-label={TEXT.TAB_ATTENTION} className="size-2 rounded-full bg-danger-solid" />}
                            {m.staff}
                            {m.substituteFor && <span className="font-normal text-muted">{TEXT.SUBSTITUTE_FOR(m.substituteFor)}</span>}
                            <DutyBadge duty={m.duty} />
                            <span className={cx("num rounded-full px-2 py-0.5 text-caption", selected ? "bg-primary-soft text-primary" : "bg-surface-muted text-body")} aria-label={TEXT.CHAIR_WAITING(waiting)}>
                                {waiting}
                            </span>
                        </button>
                    );
                })}
            </div>
            <div id="queue-doctor-panel" role="tabpanel" aria-labelledby={`queue-doctor-tab-${active.key}`}>
                <DoctorQueue key={active.key} room={{ ...active, name: room.name }} rows={rowsOf(active)} {...rest} />
            </div>
            {footer}
        </section>
    );
};

// room: from queueBoard (members: the doctors' rooms, more than one when doctors share it now); rows: the room's ordered
// rows (the one in the room included); hit(row): matches the search; canMove(row) / canPriority(row): the row can be moved /
// have its priority changed; bookedLater(room): the ended doctor still has appointments today
const QueueRoomDetail = (props) => (props.room.members?.length > 1 ? <DoctorTabsDetail {...props} /> : <SingleRoomDetail {...props} />);

export default QueueRoomDetail;
