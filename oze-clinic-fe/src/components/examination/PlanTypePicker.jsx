import { useEffect, useId, useRef, useState } from "react";
import { ChevronDown, Search, X } from "lucide-react";
import { cx } from "@/utils/cx";
import { formatNumber } from "@/utils/format";
import { norm } from "@/utils/medicalRecord";

const money = (price) => (price == null ? "—" : `${formatNumber(price)} ₫`);

// "Loại dịch vụ" of a planned service, shown like "+ Thêm dịch vụ điều trị": the chosen type with its price, and on click a
// search over the service's types (name left, price right). options: [{ id, name, price }]; value: the chosen type id.
const PlanTypePicker = ({ id, options = [], value, invalid = false, describedBy, onChange }) => {
    const [open, setOpen] = useState(false);
    const [query, setQuery] = useState("");
    const searchId = useId();
    const listId = useId();
    const inputRef = useRef(null);
    const chosen = options.find((option) => option.id === value);

    useEffect(() => {
        if (open) inputRef.current?.focus();
    }, [open]);

    const close = () => {
        setOpen(false);
        setQuery("");
    };

    const needle = norm(query.trim());
    const items = needle ? options.filter((option) => norm(option.name).includes(needle)) : options;

    if (!open) {
        return (
            <button
                id={id}
                type="button"
                className={cx("input flex cursor-pointer items-center justify-between gap-3 text-left", invalid && "border-danger")}
                aria-invalid={invalid ? true : undefined}
                aria-describedby={describedBy}
                aria-haspopup="listbox"
                onClick={() => setOpen(true)}
            >
                <span className={cx("min-w-0 truncate", chosen ? "text-ink" : "text-muted")}>{chosen ? chosen.name : "Chọn loại dịch vụ"}</span>
                <span className="flex shrink-0 items-center gap-2">
                    {chosen && <span className="num text-body">{money(chosen.price)}</span>}
                    <ChevronDown className="size-4 text-muted" aria-hidden="true" />
                </span>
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
                    Tìm loại dịch vụ
                </label>
                <div className="relative min-w-0 flex-1">
                    <Search aria-hidden="true" className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted" />
                    <input
                        ref={inputRef}
                        id={searchId}
                        type="search"
                        className="input pl-9"
                        placeholder="Tìm theo tên loại dịch vụ"
                        aria-controls={listId}
                        value={query}
                        onChange={(event) => setQuery(event.target.value)}
                    />
                </div>
                <button type="button" className="btn btn-secondary btn-icon size-10 shrink-0" aria-label="Đóng danh sách loại dịch vụ" title="Đóng" onClick={close}>
                    <X className="size-4" aria-hidden="true" />
                </button>
            </div>
            <div id={listId} className="max-h-72 overflow-y-auto">
                {items.length === 0 ? (
                    <p className="py-3 text-center text-body-sm text-muted">Không tìm thấy loại dịch vụ phù hợp.</p>
                ) : (
                    <ul className="flex flex-col" role="listbox">
                        {items.map((option) => (
                            <li key={option.id} role="option" aria-selected={option.id === value}>
                                <button
                                    type="button"
                                    className={cx(
                                        "flex w-full cursor-pointer items-baseline justify-between gap-3 rounded-md px-2 py-2 text-left outline-none hover:bg-primary-softer focus-visible:shadow-focus",
                                        option.id === value && "bg-primary-softer font-medium",
                                    )}
                                    onClick={() => {
                                        if (option.id !== value) onChange(option.id);
                                        close();
                                    }}
                                >
                                    <span className="min-w-0 text-body-sm text-ink">{option.name}</span>
                                    <span className="num shrink-0 text-body-sm text-body">{money(option.price)}</span>
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
            </div>
        </div>
    );
};

export default PlanTypePicker;
