import { CalendarClock } from "lucide-react";
import { Card } from "@/components/reception/shared";
import { phoneText } from "@/components/reception/receptionUtils";
import { cx } from "@/utils/cx";
import { SCHEDULE_TEXT } from "@/utils/messages";

// Planned day as a small calendar tile: day and month over the year; red once the day has passed (still to book)
const DateTile = ({ date, overdue }) => {
    if (!date) return <span className="w-16 shrink-0" />;
    const [year, month, day] = date.split("-");
    return (
        <span
            className={cx(
                "num flex w-16 shrink-0 flex-col items-center rounded-lg border py-1.5 leading-tight",
                overdue ? "border-danger/40 bg-danger-soft text-danger" : "border-primary-soft bg-primary-softer text-primary",
            )}
        >
            <span className="text-body font-bold">
                {day}/{month}
            </span>
            <span className="text-caption opacity-80">{year}</span>
        </span>
    );
};

// The next session of every plan being carried out that has no appointment yet (the same list as "Buổi chờ xếp giờ"),
// so the front desk books it like a follow-up. "Xếp lịch" opens the booking dialog for that patient and session.
// status: loading | ready | error; sessions: getPendingPlanSessions, already filtered by the page's search and dates.
const PlanSessionsToBook = ({ status, sessions, today, onRetry, onBook }) => (
    <Card title={`Buổi điều trị theo kế hoạch${status === "ready" ? ` (${sessions.length})` : ""}`}>
        {status === "loading" ? (
            <p className="px-5 py-4 text-body-sm text-muted">{SCHEDULE_TEXT.PENDING_LOADING}</p>
        ) : status === "error" ? (
            <p role="alert" className="px-5 py-4 text-body-sm text-danger">
                {SCHEDULE_TEXT.PENDING_ERROR}{" "}
                <button type="button" className="btn-link" onClick={onRetry}>
                    {SCHEDULE_TEXT.RETRY}
                </button>
            </p>
        ) : sessions.length === 0 ? (
            <p className="px-5 py-4 text-body-sm text-muted">{SCHEDULE_TEXT.PENDING_EMPTY}</p>
        ) : (
            <ul className="divide-y divide-border">
                {sessions.map((session) => {
                    const overdue = Boolean(session.scheduledDate && today && session.scheduledDate < today);
                    return (
                        <li key={session.stageId} className="flex items-center gap-4 px-5 py-3.5 transition-colors hover:bg-surface-tint">
                            <DateTile date={session.scheduledDate} overdue={overdue} />
                            <div className="min-w-0 flex-1">
                                <p className="flex flex-wrap items-baseline gap-x-2">
                                    <span className="font-semibold text-ink">{session.patientName}</span>
                                    <span className="num text-caption text-muted">
                                        {[session.patientCode, session.patientPhoneNumber && phoneText(session.patientPhoneNumber)].filter(Boolean).join(" · ")}
                                    </span>
                                </p>
                                <p className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-body-sm">
                                    <span className="num rounded-md bg-primary px-1.5 py-0.5 text-caption font-bold text-on-primary">
                                        {SCHEDULE_TEXT.SESSION_TAG(session.stageNumber, session.totalStages)}
                                    </span>
                                    <span className="font-medium text-ink">{session.serviceName || session.stageName}</span>
                                    {session.serviceName && session.stageName && <span className="text-body">· {session.stageName}</span>}
                                </p>
                                {session.doctorName && <p className="mt-0.5 text-caption text-muted">{session.doctorName}</p>}
                            </div>
                            <button type="button" onClick={() => onBook(session)} className="btn btn-secondary h-9 shrink-0 gap-1.5">
                                <CalendarClock className="size-4" aria-hidden="true" />
                                Xếp lịch
                            </button>
                        </li>
                    );
                })}
            </ul>
        )}
    </Card>
);

export default PlanSessionsToBook;
