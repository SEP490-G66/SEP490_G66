import { Check } from "lucide-react";
import SessionPaymentBadge from "@/components/examination/SessionPaymentBadge";
import { cx } from "@/utils/cx";
import { planProgress, planSessionList } from "@/utils/examination";
import { formatDate } from "@/utils/format";

// Right end of a session row: today's chip, "Đã làm" (with the day it was done), or the planned date
const SessionWhen = ({ session, current }) => {
    if (current) return <span className="shrink-0 rounded-full bg-primary px-2 py-0.5 text-caption font-medium text-on-primary">Hôm nay</span>;
    if (session.status === "done")
        return <span className="num shrink-0 text-caption font-medium text-success">Đã làm{session.actualDate ? ` ${formatDate(session.actualDate)}` : ""}</span>;
    return <span className="num shrink-0 text-caption text-muted">{session.date ? `Dự kiến ${formatDate(session.date)}` : "Chưa có ngày dự kiến"}</span>;
};

const SessionDot = ({ session, current }) =>
    session.status === "done" ? (
        <span className="mt-0.5 grid size-4 shrink-0 place-items-center rounded-full bg-success text-on-primary" aria-hidden="true">
            <Check className="size-3" strokeWidth={3} />
        </span>
    ) : (
        <span className="mt-0.5 grid size-4 shrink-0 place-items-center" aria-hidden="true">
            <span className={cx("size-2.5 rounded-full", current ? "bg-primary" : "bg-border-strong")} />
        </span>
    );

// "Tiến độ điều trị": sessions done out of the plan's sessions, and every session in order with its state, today's
// highlighted. plan: { services } (as in step 3); currentSessionId: today's session; titleOf(service): its name.
// Shown inside "Buổi điều trị hôm nay".
export const TreatmentProgress = ({ plan, currentSessionId, titleOf = (service) => service.name }) => {
    const sessions = planSessionList(plan.services);
    const progress = planProgress(plan.services);
    const percent = progress.total ? Math.round((progress.done / progress.total) * 100) : 0;

    return (
        <section aria-label="Tiến độ điều trị" className="flex flex-col gap-3">
            <div className="flex items-center gap-2">
                <h3 className="text-body-sm font-semibold text-ink">Tiến độ điều trị</h3>
                <span className="num rounded-full bg-primary-soft px-2 py-0.5 text-caption font-medium text-primary">
                    {progress.done}/{progress.total} buổi
                </span>
            </div>
            <ProgressBody sessions={sessions} percent={percent} currentSessionId={currentSessionId} titleOf={titleOf} />
        </section>
    );
};

const ProgressBody = ({ sessions, percent, currentSessionId, titleOf }) => (
    <>
        <div
            role="progressbar"
            aria-label="Tiến độ phương án điều trị"
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={percent}
            className="h-2 overflow-hidden rounded-full bg-surface-tint"
        >
            <div className="h-full rounded-full bg-success" style={{ width: `${percent}%` }} />
        </div>
        {sessions.length === 0 ? (
            <p className="text-body-sm text-muted">Phương án chưa có buổi điều trị nào.</p>
        ) : (
            <ol className="flex flex-col gap-2.5 text-body-sm" aria-label="Các buổi trong phương án">
                {sessions.map((session) => {
                    const isCurrent = session.id === currentSessionId;
                    return (
                        <li key={session.id} aria-current={isCurrent ? "step" : undefined} className="flex items-start gap-2.5">
                            <SessionDot session={session} current={isCurrent} />
                            <span className="flex min-w-0 flex-1 flex-col">
                                <span className="flex flex-wrap items-center gap-2">
                                    <span className={cx("font-medium", isCurrent ? "text-primary" : "text-ink")}>
                                        {titleOf(session.service)} · Buổi {session.number}
                                    </span>
                                    <SessionPaymentBadge session={session} />
                                </span>
                                {session.title && <span className="truncate text-caption text-muted">{session.title}</span>}
                            </span>
                            <SessionWhen session={session} current={isCurrent} />
                        </li>
                    );
                })}
            </ol>
        )}
    </>
);
