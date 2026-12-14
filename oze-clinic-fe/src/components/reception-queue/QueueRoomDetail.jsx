import { Link } from "react-router-dom";
import { Pencil } from "lucide-react";
import DutyBadge from "./DutyBadge";
import { OverrunBadge } from "@/components/examination/VisitTime";
import { minutesLeft, useClinicMinute } from "@/utils/visitTime";
import { PRIORITY_BADGE, PRIORITY_LABEL, clockOf } from "@/components/reception/receptionUtils";
import { NO_DOCTOR_KEY, needsDecision } from "@/utils/queueBoard";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";
import { cx } from "@/utils/cx";

// The priority column also holds the pencil that changes it, so it is wider than the check-in time
const COLS = "@2xl:grid-cols-[52px_48px_minmax(140px,1.6fr)_minmax(68px,1fr)_minmax(108px,1.3fr)_minmax(48px,0.7fr)_auto]";

// room: from queueBoard; rows: the room's ordered rows (the one in the room included); hit(row): matches the search;
// canMove(row): the row can be moved; canSetPriority(row): its priority can be changed (onPriority opens the dialog); bookedLater: the ended doctor still has appointments today
const QueueRoomDetail = ({ room, rows, hit, highlightId, canMove, onMove, canSetPriority, onPriority, onMoveAll, bookedLater, footer }) => {
    const serving = rows.find((r) => r.state === "serving");
    const waiting = rows.filter((r) => r.state !== "serving");
    const movable = waiting.filter(canMove);
    const alert = room.ended && (waiting.length > 0 || bookedLater);
    // BR-SCH-12: the visit in the room is past the end of its time held; nothing is ended or moved on its own
    const now = useClinicMinute();
    const left = serving?.slotEnd ? minutesLeft(serving.slotEnd, now) : null;
    const overrun = !room.ended && left !== null && left < 0 ? -left : 0;

    return (
        <section aria-labelledby="queue-room-title" aria-live="polite" className="@container overflow-hidden rounded-2xl border border-primary bg-canvas lg:sticky lg:top-22 lg:mt-7.5">
            <div className="flex flex-wrap items-center gap-3 border-b border-border px-5.5 py-4.5">
                <h2 id="queue-room-title" className="flex-1 font-heading text-heading-3 text-ink">
                    {room.name ?? TEXT.NO_ROOM}
                </h2>
                {room.staff && <span className="font-semibold text-ink">{room.staff}</span>}
                <DutyBadge duty={room.duty} />
            </div>

            {alert && (
                <div role="alert" className="flex flex-wrap items-center gap-3 bg-danger-soft px-5.5 py-3 font-medium text-danger">
                    <span className="min-w-60 flex-1">
                        <b>{TEXT.ENDED_ALERT(room.staff, room.name, room.endAt)}</b> {waiting.length > 0 && TEXT.ENDED_WAITING} {bookedLater && TEXT.ENDED_BOOKED}
                    </span>
                    {movable.length > 0 && (
                        <button type="button" className="btn btn-danger h-9 px-3" onClick={() => onMoveAll(movable)}>
                            {TEXT.MOVE_ALL}
                        </button>
                    )}
                    {bookedLater && (
                        <Link to={ROUTES.RECEPTION_CHECK_IN} state={{ doctor: String(room.doctorId) }} className="btn btn-secondary h-9 px-3">
                            {TEXT.RESCHEDULE}
                        </Link>
                    )}
                </div>
            )}

            {overrun > 0 && (
                <div role="alert" className="flex flex-wrap items-center gap-3 bg-danger-soft px-5.5 py-3 font-medium text-danger">
                    <span className="min-w-60 flex-1">
                        <b>{TEXT.OVERRUN_ALERT(room.staff, room.name, overrun)}</b> {waiting.length > 0 && TEXT.OVERRUN_WAITING(waiting.length)}
                    </span>
                    {movable.length > 0 && (
                        <button type="button" className="btn btn-secondary h-9 px-3" onClick={() => onMoveAll(movable, "")}>
                            {TEXT.MOVE_ALL}
                        </button>
                    )}
                </div>
            )}

            {room.key !== NO_DOCTOR_KEY && (
                <div className="border-b border-border bg-primary-softer px-5.5 py-3.5">
                    <small className="block text-body-sm text-muted">{TEXT.SERVING[room.tab]}</small>
                    {serving ? (
                        <span className="flex flex-wrap items-center gap-2">
                            <b className="text-body text-ink">{serving.patientName}</b>
                            <OverrunBadge slotEnd={serving.slotEnd} now={now} />
                        </span>
                    ) : (
                        <span className="text-placeholder">—</span>
                    )}
                </div>
            )}

            <div aria-hidden="true" className={cx("hidden gap-3 border-b border-border bg-surface-tint px-4 py-2.5 text-body-sm font-medium text-muted @2xl:grid", COLS)}>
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
                        return (
                            <li
                                key={r.key}
                                data-appointment-row={r.appointmentId}
                                className={cx(
                                    "grid grid-cols-[36px_1fr] items-center gap-x-3 gap-y-2 border-t border-border px-4 py-3.5 first:border-t-0 @2xl:min-h-18",
                                    COLS,
                                    hit(r) && "bg-warning-soft",
                                    highlightId === r.appointmentId && "bg-warning-soft ring-2 ring-inset ring-warning-solid",
                                )}
                            >
                                <span className="num text-heading-3 font-bold text-ink" aria-label={`${TEXT.ROOM_COLUMNS[0]} ${i + 1}`}>
                                    {i + 1}
                                </span>
                                <span className="@max-2xl:hidden">
                                    {r.number != null && <span className="num inline-grid h-7 min-w-9 place-items-center rounded-lg bg-surface-muted px-1.5 font-semibold text-ink">{String(r.number).padStart(2, "0")}</span>}
                                </span>
                                <span className="min-w-0">
                                    <b className="block text-body font-semibold text-ink">
                                        {r.patientName}
                                        {r.number != null && <span className="num ml-1.5 font-normal text-muted @2xl:hidden">· {String(r.number).padStart(2, "0")}</span>}
                                    </b>
                                    <small className="block text-body-sm text-muted">{r.patientCode}</small>
                                    {r.allergies.length > 0 && <span className="badge badge-danger mt-1 flex w-fit whitespace-normal">{TEXT.ALLERGY(r.allergies)}</span>}
                                </span>
                                <span className="flex flex-wrap gap-1.5 @max-2xl:col-start-2">
                                    {r.state === "called" ? <span className="badge badge-warning">{TEXT.CALLED}</span> : <span className="badge badge-neutral">{TEXT.WAITING}</span>}
                                    {decide ? <span className="badge badge-danger">{TEXT.ABSENT_MANY(r.skips)}</span> : r.absent && <span className="badge badge-danger">{TEXT.ABSENT}</span>}
                                </span>
                                <span className="@max-2xl:col-start-2">
                                    <span className="flex items-center gap-1">
                                        {r.priority > 0 ? (
                                            <span className={cx("badge", PRIORITY_BADGE[r.priority])}>{PRIORITY_LABEL[r.priority]}</span>
                                        ) : (
                                            <span className="badge badge-neutral">{TEXT.PRIORITY_NONE}</span>
                                        )}
                                        {canSetPriority?.(r) && (
                                            <button
                                                type="button"
                                                className="btn btn-icon size-8 shrink-0 text-muted hover:bg-surface-tint hover:text-primary"
                                                aria-label={TEXT.PRIORITY_FOR(r.patientName)}
                                                title={TEXT.PRIORITY_TITLE}
                                                onClick={() => onPriority(r)}
                                            >
                                                <Pencil className="size-4" aria-hidden="true" />
                                            </button>
                                        )}
                                    </span>
                                    {r.priority > 0 && r.priorityReason && <small className="mt-1 block text-caption text-body">{r.priorityReason}</small>}
                                </span>
                                <span className="num text-ink @max-2xl:col-start-2">{clockOf(r.checkInAt)}</span>
                                <span className="flex @2xl:justify-center @max-2xl:col-start-2">
                                    {canMove(r) && (
                                        <button type="button" className="btn btn-secondary h-9 border-primary px-3 text-primary hover:bg-primary-softer" aria-label={TEXT.MOVE_FOR(r.patientName)} onClick={() => onMove(r)}>
                                            {TEXT.MOVE}
                                        </button>
                                    )}
                                </span>
                            </li>
                        );
                    })}
                </ol>
            ) : (
                <p className="px-5.5 py-8 text-center text-body-sm text-muted">{TEXT.EMPTY}</p>
            )}
            {footer}
        </section>
    );
};

export default QueueRoomDetail;
