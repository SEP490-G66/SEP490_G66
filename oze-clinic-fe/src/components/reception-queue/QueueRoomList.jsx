import DutyBadge from "./DutyBadge";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

// groups: [{ kind, rooms: [{ key, name, staff, duty, waiting }] }]; selected: the key of the open room
const QueueRoomList = ({ groups, selected, onSelect }) => (
    <div role="listbox" aria-label={TEXT.ROOMS_LABEL} className="flex flex-col gap-1.5 lg:sticky lg:top-22 lg:-mx-1.5 lg:max-h-[calc(100dvh-7rem)] lg:overflow-y-auto lg:px-1.5 lg:pb-1.5">
        {groups.map((g, i) => (
            <div key={g.kind} role="group" aria-label={TEXT.TABS[g.kind]} className="flex flex-col gap-1.5">
                <div className={cx("flex items-end justify-between px-1 pb-1.5 text-body-sm font-semibold text-muted", i > 0 && "pt-2")}>
                    <span>{TEXT.TABS[g.kind]}</span>
                    <span className="num">{g.rooms.reduce((sum, r) => sum + r.waiting, 0)}</span>
                </div>
                {g.rooms.map((r) => {
                    const on = r.key === selected;
                    return (
                        <button
                            key={r.key}
                            type="button"
                            role="option"
                            aria-selected={on}
                            aria-label={TEXT.WAITING_IN(r.name ?? TEXT.NO_ROOM, r.waiting)}
                            onClick={() => onSelect(r.key)}
                            className={cx(
                                "grid grid-cols-[1fr_auto] items-center gap-x-3 rounded-lg border-primary bg-canvas text-left hover:bg-primary-softer focus-visible:outline-3 focus-visible:outline-offset-2 focus-visible:outline-primary-soft",
                                on ? "border-2 bg-primary-softer px-3.25 py-1.75" : "border px-3.5 py-2",
                            )}
                        >
                            <span className="flex min-w-0 flex-col gap-px">
                                <span className="text-body font-semibold text-ink">{r.name ?? TEXT.NO_ROOM}</span>
                                {r.staff && <span className="truncate text-body-sm font-semibold text-ink">{r.staff}</span>}
                                {r.substituteFor && <span className="text-body-sm text-muted">{TEXT.SUBSTITUTE_FOR(r.substituteFor)}</span>}
                                {(r.session || r.duty) && (
                                    <span className="mt-1 flex flex-wrap items-center gap-1.5">
                                        {r.session && <span className="text-body-sm text-muted">{TEXT.SESSION[r.session]}</span>}
                                        <DutyBadge duty={r.duty} className="w-fit" />
                                    </span>
                                )}
                            </span>
                            <strong className="num font-heading text-heading-2 leading-none text-ink">{r.waiting}</strong>
                        </button>
                    );
                })}
            </div>
        ))}
    </div>
);

export default QueueRoomList;
