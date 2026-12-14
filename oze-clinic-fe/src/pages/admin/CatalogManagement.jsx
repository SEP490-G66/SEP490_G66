import { useEffect, useState } from "react";
import { CheckCircle2, ListChecks, Pencil } from "lucide-react";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";
import Pagination from "@/components/ui/Pagination";
import SearchInput from "@/components/ui/SearchInput";
import Toggle from "@/components/ui/Toggle";
import useAsync from "@/hooks/useAsync";
import { CATALOG_LIMITS, getIcd10Page, getProcedurePage, saveIcd10Code, saveProcedure } from "@/services/catalogService";
import { cx } from "@/utils/cx";
import { formatCurrency, formatNumber } from "@/utils/format";
import { isRequiredEmpty, requiredMessage } from "@/utils/validation";

// "Danh mục mã ICD-10" and "Danh mục thủ thuật" of the clinic manager: doctors pick the final diagnosis and the
// procedures of a treatment session from them. An entry is turned off, never deleted (past records keep it).
// A procedure has a price: a session's procedure whose name is in the list is charged at it.

const SEARCH_DELAY_MS = 300;
const SKELETON_ROW_COUNT = 3;
const STATUS_OPTIONS = [
    { value: "active", label: "Đang dùng" },
    { value: "inactive", label: "Ngừng dùng" },
];

const ICD10 = {
    title: "Mã ICD-10",
    noun: "mã",
    addLabel: "Thêm mã ICD-10",
    searchPlaceholder: "Tìm theo mã, tên bệnh hoặc nhóm",
    emptyText: "Bấm “Thêm mã ICD-10” để tạo mã đầu tiên.",
    load: getIcd10Page,
    save: saveIcd10Code,
    columns: [
        { label: "Mã", render: (item) => <span className="num font-semibold">{item.code}</span>, primary: true },
        { label: "Tên bệnh", render: (item) => item.name },
        { label: "Nhóm", render: (item) => item.groupName || <span className="text-muted">—</span> },
    ],
    emptyForm: { code: "", name: "", groupName: "", isActive: true },
    toForm: (item) => ({ code: item.code, name: item.name, groupName: item.groupName, isActive: item.isActive }),
    validate: (form) => {
        const errors = {};
        if (isRequiredEmpty(form.code)) errors.code = requiredMessage("mã ICD-10");
        else if (form.code.trim().length > CATALOG_LIMITS.CODE_MAX) errors.code = `Mã tối đa ${CATALOG_LIMITS.CODE_MAX} ký tự.`;
        if (isRequiredEmpty(form.name)) errors.name = requiredMessage("tên bệnh");
        else if (form.name.trim().length > CATALOG_LIMITS.NAME_MAX) errors.name = `Tên bệnh tối đa ${CATALOG_LIMITS.NAME_MAX} ký tự.`;
        if (form.groupName.trim().length > CATALOG_LIMITS.GROUP_MAX) errors.groupName = `Tên nhóm tối đa ${CATALOG_LIMITS.GROUP_MAX} ký tự.`;
        return errors;
    },
    fields: (input) => (
        <>
            <FormField id="catalog-code" label="Mã ICD-10" required error={input.errors.code}>
                <input {...input.props("code")} className="input" placeholder="Ví dụ: K02.1" maxLength={CATALOG_LIMITS.CODE_MAX} />
            </FormField>
            <FormField id="catalog-name" label="Tên bệnh" required error={input.errors.name}>
                <input {...input.props("name")} className="input" placeholder="Ví dụ: Sâu ngà răng" maxLength={CATALOG_LIMITS.NAME_MAX} />
            </FormField>
            <FormField id="catalog-groupName" label="Nhóm" error={input.errors.groupName}>
                <input {...input.props("groupName")} className="input" placeholder="Ví dụ: Sâu răng" maxLength={CATALOG_LIMITS.GROUP_MAX} />
            </FormField>
        </>
    ),
};

// Digits of the price typed ("300.000" → "300000"), at most 10
const priceDigits = (value) => String(value ?? "").replace(/\D/g, "").slice(0, 10);

const PROCEDURES = {
    title: "Thủ thuật",
    noun: "thủ thuật",
    addLabel: "Thêm thủ thuật",
    searchPlaceholder: "Tìm theo tên thủ thuật",
    emptyText: "Bấm “Thêm thủ thuật” để tạo thủ thuật đầu tiên. Thủ thuật có trong danh mục được tính theo đơn giá ở đây.",
    load: getProcedurePage,
    save: saveProcedure,
    columns: [
        { label: "Tên thủ thuật", render: (item) => item.name, primary: true },
        { label: "Đơn giá", render: (item) => <span className="num">{formatCurrency(item.price)}</span> },
    ],
    emptyForm: { name: "", price: "", unit: "", isActive: true },
    toForm: (item) => ({ name: item.name, price: String(item.price), unit: item.unit, isActive: item.isActive }),
    validate: (form) => {
        const errors = {};
        const price = priceDigits(form.price);
        if (isRequiredEmpty(form.name)) errors.name = requiredMessage("tên thủ thuật");
        else if (form.name.trim().length > CATALOG_LIMITS.NAME_MAX) errors.name = `Tên thủ thuật tối đa ${CATALOG_LIMITS.NAME_MAX} ký tự.`;
        if (!price) errors.price = "Nhập đơn giá (nhập 0 nếu không tính tiền).";
        else if (Number(price) > CATALOG_LIMITS.PRICE_MAX) errors.price = `Đơn giá tối đa ${formatNumber(CATALOG_LIMITS.PRICE_MAX)} ₫.`;
        return errors;
    },
    fields: (input) => (
        <>
            <FormField id="catalog-name" label="Tên thủ thuật" required error={input.errors.name}>
                <input {...input.props("name")} className="input" placeholder="Ví dụ: Lấy cao răng" maxLength={CATALOG_LIMITS.NAME_MAX} />
            </FormField>
            <FormField id="catalog-price" label="Đơn giá (₫)" required error={input.errors.price}>
                <input
                    {...input.props("price")}
                    value={priceDigits(input.form.price) ? formatNumber(Number(priceDigits(input.form.price))) : ""}
                    className="input num"
                    inputMode="numeric"
                    placeholder="Ví dụ: 300.000"
                />
            </FormField>
        </>
    ),
};

const CatalogFormPopup = ({ config, item, onClose, onSaved }) => {
    const editing = Boolean(item);
    const [form, setForm] = useState(() => (editing ? config.toForm(item) : config.emptyForm));
    const [errors, setErrors] = useState({});
    const [saving, setSaving] = useState(false);

    const props = (name) => ({
        id: `catalog-${name}`,
        name,
        value: form[name],
        "aria-invalid": Boolean(errors[name]),
        "aria-describedby": errors[name] ? `catalog-${name}-error` : undefined,
        onChange: (event) => {
            setForm((current) => ({ ...current, [name]: event.target.value }));
            setErrors((current) => ({ ...current, [name]: undefined, form: undefined }));
        },
    });

    const handleSubmit = async (event) => {
        event.preventDefault();
        const nextErrors = config.validate(form);
        setErrors(nextErrors);
        if (Object.keys(nextErrors).length > 0) {
            event.currentTarget.querySelector('[aria-invalid="true"]')?.focus();
            return;
        }
        setSaving(true);
        const result = await config.save(item?.id ?? null, form);
        setSaving(false);
        if (!result.success) {
            setErrors(result.errors ?? {});
            return;
        }
        onSaved(result.message);
    };

    return (
        <Modal title={editing ? `Sửa ${config.noun}` : config.addLabel} onClose={onClose} closeDisabled={saving}>
            <form noValidate onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
                {errors.form && (
                    <p role="alert" className="alert alert-danger">
                        {errors.form}
                    </p>
                )}
                {config.fields({ form, errors, props })}
                {editing && (
                    <FormField id="catalog-active" label="Trạng thái">
                        <div className="flex h-11 items-center gap-3">
                            <Toggle
                                key={`catalog-active-${form.isActive}`}
                                checked={form.isActive}
                                disabled={saving}
                                label={form.isActive ? "Chuyển sang Ngừng dùng" : "Chuyển sang Đang dùng"}
                                onChange={(next) => {
                                    setForm((current) => ({ ...current, isActive: next }));
                                    return true;
                                }}
                            />
                            <span className="text-label text-ink">{form.isActive ? "Đang dùng" : "Ngừng dùng"}</span>
                        </div>
                    </FormField>
                )}
                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={saving}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        Lưu
                    </button>
                </div>
            </form>
        </Modal>
    );
};

const CatalogPage = ({ config }) => {
    const [searchInput, setSearchInput] = useState("");
    const [search, setSearch] = useState("");
    const [status, setStatus] = useState("");
    const [page, setPage] = useState(1);
    const [reloadKey, setReloadKey] = useState(0);
    const [dialog, setDialog] = useState(null);
    const [notice, setNotice] = useState(null);

    const { loading, value: result } = useAsync(() => config.load({ search, status, page }), [search, status, page, reloadKey]);

    useEffect(() => {
        const next = searchInput.trim();
        if (next === search) return undefined;
        const timer = setTimeout(() => {
            setSearch(next);
            setPage(1);
        }, SEARCH_DELAY_MS);
        return () => clearTimeout(timer);
    }, [searchInput, search]);

    const data = result?.success ? result.data : null;
    const items = data?.items ?? [];
    const filtered = Boolean(search || status);
    const firstItem = data ? (data.page - 1) * data.pageSize + 1 : 0;
    const columnCount = config.columns.length + 3;

    const handleSaved = (message) => {
        setDialog(null);
        setNotice(message);
        setReloadKey((current) => current + 1);
    };

    return (
        <div className="flex flex-col gap-6">
            <div className="page-header mb-0 items-center">
                <div>
                    <h1 className="page-title">{config.title}</h1>
                    <p className="page-description num">{data ? `${data.totalItems} ${config.noun}` : " "}</p>
                </div>
                <button type="button" className="btn btn-primary" onClick={() => setDialog({ item: null })}>
                    {config.addLabel}
                </button>
            </div>

            <div role="status">
                {notice && (
                    <p className="alert alert-success">
                        <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                        <span className="flex-1">{notice}</span>
                        <button type="button" className="btn btn-link h-auto text-caption" onClick={() => setNotice(null)}>
                            Đóng
                        </button>
                    </p>
                )}
                {result && !result.success && <p className="alert alert-danger">{result.message || "Không tải được danh mục."}</p>}
            </div>

            <FilterBar
                canClear={Boolean(filtered || searchInput)}
                onClear={() => {
                    setSearchInput("");
                    setSearch("");
                    setStatus("");
                    setPage(1);
                }}
            >
                <SearchInput id="catalog-search" label={`Tìm ${config.noun}`} placeholder={config.searchPlaceholder} value={searchInput} onChange={setSearchInput} className={FILTER_SEARCH_CLASS} />
                <FilterSelect
                    id="catalog-status-filter"
                    label="Trạng thái"
                    options={STATUS_OPTIONS}
                    value={status}
                    onChange={(value) => {
                        setStatus(value);
                        setPage(1);
                    }}
                    className={FILTER_SELECT_CLASS}
                />
            </FilterBar>

            <div>
                <div className="table-wrap">
                    <table className="table table-stack" aria-busy={loading}>
                        <thead>
                            <tr>
                                <th scope="col">STT</th>
                                {config.columns.map((column) => (
                                    <th key={column.label} scope="col">
                                        {column.label}
                                    </th>
                                ))}
                                <th scope="col">Trạng thái</th>
                                <th scope="col">
                                    <span className="sr-only">Thao tác</span>
                                </th>
                            </tr>
                        </thead>
                        <tbody>
                            {loading &&
                                Array.from({ length: SKELETON_ROW_COUNT }, (_, index) => (
                                    <tr key={index} aria-hidden="true">
                                        {Array.from({ length: columnCount }, (_, cell) => (
                                            <td key={cell}>
                                                <div className="skeleton h-4 w-full max-w-32" />
                                            </td>
                                        ))}
                                    </tr>
                                ))}
                            {!loading && items.length === 0 && (
                                <tr>
                                    <td colSpan={columnCount}>
                                        <div className="empty-state">
                                            <ListChecks className="empty-state-icon" aria-hidden="true" />
                                            <p className="empty-state-title">{filtered ? `Không tìm thấy ${config.noun} phù hợp` : `Chưa có ${config.noun} nào`}</p>
                                            <p className="empty-state-text">{filtered ? "Thử đổi từ khóa hoặc bộ lọc." : config.emptyText}</p>
                                        </div>
                                    </td>
                                </tr>
                            )}
                            {!loading &&
                                items.map((item, index) => (
                                    <tr key={item.id}>
                                        <td data-hide-stack className="num">
                                            {firstItem + index}
                                        </td>
                                        {config.columns.map((column) => (
                                            <td key={column.label} data-primary={column.primary || undefined} data-label={column.primary ? undefined : column.label} className={column.primary ? "cell-primary" : undefined}>
                                                {column.render(item)}
                                            </td>
                                        ))}
                                        <td data-label="Trạng thái">
                                            <span className={cx("badge", item.isActive ? "badge-success" : "badge-neutral")}>{item.isActive ? "Đang dùng" : "Ngừng dùng"}</span>
                                        </td>
                                        <td data-actions>
                                            <div className="flex justify-end gap-2">
                                                <button type="button" className="btn btn-secondary btn-icon size-8" aria-label={`Sửa ${config.noun}`} title="Sửa" onClick={() => setDialog({ item })}>
                                                    <Pencil className="size-4" aria-hidden="true" />
                                                </button>
                                            </div>
                                        </td>
                                    </tr>
                                ))}
                        </tbody>
                    </table>
                </div>
                {data?.totalItems > 0 && (
                    <div className="mt-4 flex justify-end">
                        <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} label={`Phân trang danh mục ${config.noun}`} />
                    </div>
                )}
            </div>

            {dialog && <CatalogFormPopup config={config} item={dialog.item} onClose={() => setDialog(null)} onSaved={handleSaved} />}
        </div>
    );
};

export const Icd10Management = () => <CatalogPage key="icd10" config={ICD10} />;
export const ProcedureCatalogManagement = () => <CatalogPage key="procedures" config={PROCEDURES} />;
