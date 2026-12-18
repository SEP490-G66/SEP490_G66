import { useEffect, useId, useRef, useState } from "react";
import { Search, X } from "lucide-react";
import { formatNumber } from "@/utils/format";
import { norm } from "@/utils/medicalRecord";

// "+ Thêm dịch vụ điều trị": opens a search over the catalog, grouped by service. A service with types lists its types
// (the type is what is done: "Điều trị tủy răng" of "Nha khoa tổng quát"); a service without types is listed as itself.
// Each entry shows its price list price. The same service or type can be picked again (another tooth, another area).
// catalog: [{ serviceId, name }]; typeOptionsOf(service) -> [{ id, name, price, unit }]; priceOf(service) -> price or null.
// failed: the catalog could not be loaded. onPick({ serviceId, name, typeId }) adds it to the plan.
const PlanServicePicker = ({ catalog = [], typeOptionsOf, priceOf, failed = false, onPick }) => {
    const [open, setOpen] = useState(false);
    const [query, setQuery] = useState("");
    const searchId = useId();
    const listId = useId();
    const inputRef = useRef(null);

    useEffect(() => {
        if (open) inputRef.current?.focus();
    }, [open]);

    const close = () => {
        setOpen(false);
        setQuery("");
    };

    const needle = norm(query.trim());
    const groups = catalog
        .map((entry) => {
            const types = typeOptionsOf({ serviceId: entry.serviceId });
            const items = types.length
                ? types.map((type) => ({ key: `${entry.serviceId}-${type.id}`, typeId: type.id, name: type.name, price: type.price }))
                : [{ key: String(entry.serviceId), typeId: "", name: entry.name, price: priceOf({ serviceId: entry.serviceId, typeId: "", quantity: 1 }) }];
            const groupMatches = needle && norm(entry.name).includes(needle);
            return { ...entry, items: needle && !groupMatches ? items.filter((item) => norm(item.name).includes(needle)) : items };
        })
        .filter((group) => group.items.length);

    const pick = (group, item) => {
        onPick({ serviceId: group.serviceId, name: group.name, typeId: item.typeId });
        close();
    };

    if (!open) {
        return (
            <button
                type="button"
                className="flex h-11 cursor-pointer items-center justify-center rounded-[10px] border border-dashed border-primary text-body-sm font-medium text-primary outline-none hover:bg-primary-softer focus-visible:shadow-focus"
                onClick={() => setOpen(true)}
            >
                + Thêm dịch vụ điều trị
            </button>
        );
    }

    return (
        <div
            className="flex flex-col gap-2 rounded-[10px] border border-primary p-3"
            onKeyDown={(event) => {
                if (event.key === "Escape") close();
            }}
        >
            <div className="flex items-center gap-2">
                <label htmlFor={searchId} className="sr-only">
                    Tìm dịch vụ điều trị
                </label>
                <div className="relative min-w-0 flex-1">
                    <Search aria-hidden="true" className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted" />
                    <input
                        ref={inputRef}
                        id={searchId}
                        type="search"
                        className="input pl-9"
                        placeholder="Tìm theo tên dịch vụ, ví dụ: trám răng"
                        aria-controls={listId}
                        value={query}
                        disabled={failed}
                        onChange={(event) => setQuery(event.target.value)}
                    />
                </div>
                <button type="button" className="btn btn-secondary btn-icon size-10 shrink-0" aria-label="Đóng danh sách dịch vụ" title="Đóng" onClick={close}>
                    <X className="size-4" aria-hidden="true" />
                </button>
            </div>
            <div id={listId} className="max-h-72 overflow-y-auto">
                {failed ? (
                    <p role="alert" className="py-3 text-center text-body-sm text-danger">
                        Không tải được danh mục dịch vụ. Tải lại trang để thử lại.
                    </p>
                ) : groups.length === 0 ? (
                    <p className="py-3 text-center text-body-sm text-muted">{catalog.length ? "Không tìm thấy dịch vụ phù hợp." : "Chưa có dịch vụ nào trong danh mục."}</p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {groups.map((group) => (
                            <li key={group.serviceId}>
                                <p className="px-2 pb-1 text-caption font-semibold tracking-wide text-muted uppercase">{group.name}</p>
                                <ul className="flex flex-col">
                                    {group.items.map((item) => (
                                        <li key={item.key}>
                                            <button
                                                type="button"
                                                className="flex w-full cursor-pointer items-baseline justify-between gap-3 rounded-md px-2 py-2 text-left outline-none hover:bg-primary-softer focus-visible:shadow-focus"
                                                onClick={() => pick(group, item)}
                                            >
                                                <span className="min-w-0 text-body-sm text-ink">{item.name}</span>
                                                <span className="num shrink-0 text-body-sm text-body">{item.price == null ? "—" : `${formatNumber(item.price)} ₫`}</span>
                                            </button>
                                        </li>
                                    ))}
                                </ul>
                            </li>
                        ))}
                    </ul>
                )}
            </div>
        </div>
    );
};

export default PlanServicePicker;
