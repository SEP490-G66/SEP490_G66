import { cx } from "@/utils/cx";
import ClinicalExamSection from "./ClinicalExamSection";

const STATE = {
    done: { label: "Đã làm", badge: "badge-success" },
    current: { label: "Đang ghi", badge: "badge-info" },
    pending: { label: "Chưa làm", badge: "badge-neutral" },
};

// "Việc làm hôm nay": the services of the plan done in this visit (the next session of each one, and those already
// finished today). The doctor records them one by one; "Chuyển sang Kê đơn thuốc" once at least one is done.
// sessions: from todayTreatmentSessions; currentId: the session being recorded; titleOf(service): the service's name.
const TodayTreatmentList = ({ sessions, currentId, titleOf, disabled = false, onPick, onDone }) => (
    <ClinicalExamSection
        title="Việc làm hôm nay"
        action={
            onDone && (
                <button type="button" className="btn btn-secondary h-9 px-3 text-body-sm" disabled={disabled} onClick={onDone}>
                    Chuyển sang Kê đơn thuốc
                </button>
            )
        }
    >
        <ul className="flex flex-col gap-2">
            {sessions.map((session) => {
                const current = session.id === currentId;
                const state = session.status === "done" ? STATE.done : current ? STATE.current : STATE.pending;
                return (
                    <li key={session.id}>
                        <button
                            type="button"
                            disabled={disabled || current}
                            onClick={() => onPick(session.id)}
                            aria-current={current ? "true" : undefined}
                            className={cx(
                                "flex w-full items-center justify-between gap-3 rounded-[10px] border px-3.5 py-2.5 text-left outline-none focus-visible:shadow-focus",
                                current ? "border-primary bg-primary-softer" : "border-border bg-surface hover:bg-surface-tint",
                                !current && !disabled && "cursor-pointer",
                            )}
                        >
                            <span className="min-w-0">
                                <span className="block truncate font-semibold text-ink">{titleOf(session.service)}</span>
                                <span className="block truncate text-caption text-muted">
                                    Buổi {session.number}/{session.sessionCount}
                                    {session.title ? ` · ${session.title}` : ""}
                                </span>
                            </span>
                            <span className={cx("badge shrink-0", state.badge)}>{state.label}</span>
                        </button>
                    </li>
                );
            })}
        </ul>
    </ClinicalExamSection>
);

export default TodayTreatmentList;
