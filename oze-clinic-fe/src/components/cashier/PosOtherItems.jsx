import { ChevronDown } from "lucide-react";
import { money } from "@/components/reception/receptionUtils";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";
import { LabelBadge } from "./cashierUi";
import { ItemLines } from "./PosDueList";

const ItemList = ({ rows }) => (
    <ul className="divide-y divide-border border-t border-border">
        {rows.map((row) => (
            <li key={row.key} className="flex items-start justify-between gap-4 px-5 py-3">
                <span className="min-w-0">
                    <span className="block font-medium text-body">{row.name}</span>
                    {row.sub.length > 0 && <span className="block text-caption text-muted">{row.sub.join(" · ")}</span>}
                    <ItemLines items={row.items} />
                </span>
                <span className="flex shrink-0 flex-col items-end gap-1">
                    <span className="num text-body">{money(row.value)}</span>
                    <LabelBadge map={T.ITEM_STATUS} value={row.status} />
                </span>
            </li>
        ))}
    </ul>
);

// What takes no money now (not done yet, already paid, a transfer waiting). Beside items to take: folded away as
// "Các khoản khác". Nothing to take (standalone): the patient's items, open, the badges saying why.
const PosOtherItems = ({ rows, standalone }) => {
    const title = (
        <span className="font-heading text-heading-3 text-ink">
            {standalone ? T.ITEMS_TITLE : T.OTHERS} <span className="num text-muted">({rows.length})</span>
        </span>
    );
    if (standalone)
        return (
            <section className="overflow-hidden rounded-lg border border-border bg-canvas">
                <div className="flex flex-wrap items-center justify-between gap-3 px-5 py-4">
                    {title}
                    <span className="badge badge-neutral">{T.NONE_DUE}</span>
                </div>
                {rows.length > 0 && <ItemList rows={rows} />}
            </section>
        );
    if (rows.length === 0) return null;
    return (
        <details className="group overflow-hidden rounded-lg border border-border bg-canvas">
            <summary className="flex cursor-pointer list-none items-center justify-between gap-3 px-5 py-4 hover:bg-surface-tint [&::-webkit-details-marker]:hidden">
                {title}
                <ChevronDown className="size-5 shrink-0 text-muted transition-transform group-open:rotate-180" aria-hidden="true" />
            </summary>
            <ItemList rows={rows} />
        </details>
    );
};

export default PosOtherItems;
