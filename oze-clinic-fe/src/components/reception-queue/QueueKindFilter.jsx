import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

// counts: { all, kham, xq, tp } patients waiting; value: "all" or a QUEUE_TABS key
const QueueKindFilter = ({ counts, value, onChange }) => (
    <div role="group" aria-label={TEXT.KINDS_LABEL} className="grid grid-cols-2 gap-2.5 sm:grid-cols-[repeat(4,minmax(0,220px))]">
        {[["all", TEXT.ALL], ...Object.entries(TEXT.TABS)].map(([key, label]) => {
            const on = key === value;
            return (
                <button
                    key={key}
                    type="button"
                    aria-pressed={on}
                    onClick={() => onChange(key)}
                    className={cx("rounded-lg border border-primary px-4 py-2 text-left", on ? "bg-primary text-white" : "bg-canvas hover:bg-primary-softer")}
                >
                    <strong className={cx("num block font-heading text-heading-2 leading-tight", on ? "text-white" : "text-ink")}>{counts[key] ?? 0}</strong>
                    <span className={cx("block text-body-sm whitespace-nowrap", on ? "text-white" : "text-muted")}>{label}</span>
                </button>
            );
        })}
    </div>
);

export default QueueKindFilter;
