import { useEffect, useState } from "react";
import { ListOrdered, Pencil, Stethoscope } from "lucide-react";
import { toast } from "react-toastify";
import DeactivateServicePopup from "@/components/popup/service/DeactivateServicePopup";
import ServiceFormPopup from "@/components/popup/service/ServiceFormPopup";
import ServiceTypesPopup from "@/components/popup/service/ServiceTypesPopup";
import SessionTemplatePopup from "@/components/popup/service/SessionTemplatePopup";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import Pagination from "@/components/ui/Pagination";
import SearchInput from "@/components/ui/SearchInput";
import Toggle from "@/components/ui/Toggle";
import useAsync from "@/hooks/useAsync";
import { activateService, getServices, saveSessionTemplate } from "@/services/serviceManagementService";
import { cx } from "@/utils/cx";
import { ROOM_TYPE_OPTIONS, ROOM_TYPES, roomTypeLabel } from "@/utils/constants/room";

const SEARCH_DELAY_MS = 300;
const SKELETON_ROW_COUNT = 5;
const COLUMN_COUNT = 8;

const STATUS_OPTIONS = [
    { value: "active", label: "Đang hoạt động" },
    { value: "inactive", label: "Ngừng hoạt động" },
];

const priceFormatter = new Intl.NumberFormat("vi-VN");

const PriceCell = ({ service }) => {
    if (service.price === 0) return <span className="font-semibold text-ink">Miễn phí</span>;
    // Amount in tabular figures so the column lines up; "Từ" and the currency stay quiet beside it
    return (
        <span className="inline-flex items-baseline justify-end gap-1 whitespace-nowrap tabular-nums">
            {service.priceFrom && <span className="text-caption text-muted">Từ</span>}
            <span className="font-semibold text-ink">{priceFormatter.format(service.price)}</span>
            <span className="text-caption text-muted">đ</span>
        </span>
    );
};

const ServiceRow = ({ service, index, selected, onOpen, onEdit, onEditTemplate, onToggleActive }) => {
    const dimmed = !service.isActive;
    const hasTemplate = service.sessionTemplate.length > 0;

    return (
        <tr
            className={cx("cursor-pointer", selected && "shadow-[inset_3px_0_0_var(--color-primary)]")}
            aria-selected={selected}
            onClick={() => onOpen(service)}
        >
            <td data-hide-stack className={cx("num", dimmed && "opacity-60")}>{index}</td>
            <td data-label="Mã" className={cx("num whitespace-nowrap", dimmed && "opacity-60")}>{service.code}</td>
            <td data-primary className={cx("min-w-56", dimmed && "opacity-60")}>
                {/* Only the name: the description and the types show in the detail opened by clicking the row */}
                <p className="font-semibold text-ink">{service.name}</p>
            </td>
            <td data-label="Loại phòng" className={cx("whitespace-nowrap", dimmed && "opacity-60")}>{roomTypeLabel(service.roomType) || "—"}</td>
            <td data-label="Giá tham khảo" className={cx("num whitespace-nowrap text-right", dimmed && "opacity-60")}>
                <PriceCell service={service} />
            </td>
            <td data-label="Thời lượng" className={cx("num whitespace-nowrap", dimmed && "opacity-60")}>
                {service.durationMinutes ? `${service.durationMinutes} phút` : "—"}
            </td>
            <td data-label="Trạng thái">
                <span className={cx("badge", service.isActive ? "badge-success" : "badge-neutral")}>
                    {service.isActive ? "Đang hoạt động" : "Ngừng hoạt động"}
                </span>
            </td>
            <td data-actions>
                <div className="flex items-center justify-end gap-3">
                    {/* X-ray services are ordered during a visit, never planned in sessions; a service with several types
                        sets its sessions on each type (in the types popup opened by clicking the row) */}
                    {service.roomType !== ROOM_TYPES.XRAY && !service.hasVariants && (
                        <button
                            type="button"
                            className={cx("btn btn-icon size-8", hasTemplate ? "btn-secondary border-primary text-primary" : "btn-secondary")}
                            aria-label={`Các bước điều trị ${service.code}${hasTemplate ? ` (${service.sessionTemplate.length} buổi)` : ""}`}
                            title={hasTemplate ? `Các bước điều trị · ${service.sessionTemplate.length} buổi` : "Các bước điều trị"}
                            onClick={(event) => {
                                event.stopPropagation();
                                onEditTemplate(service);
                            }}
                        >
                            <ListOrdered className="size-4" aria-hidden="true" />
                        </button>
                    )}
                    <button
                        type="button"
                        className="btn btn-secondary btn-icon size-8"
                        aria-label={`Chỉnh sửa ${service.code}`}
                        title="Chỉnh sửa"
                        onClick={(event) => {
                            event.stopPropagation();
                            onEdit(service);
                        }}
                    >
                        <Pencil className="size-4" aria-hidden="true" />
                    </button>
                    <Toggle
                        key={`${service.id}-${service.isActive}`}
                        checked={service.isActive}
                        label={service.isActive ? `Ngừng hoạt động ${service.code}` : `Kích hoạt ${service.code}`}
                        onChange={(next) => onToggleActive(service, next)}
                    />
                </div>
            </td>
        </tr>
    );
};

const ServiceManagement = () => {
    const [searchInput, setSearchInput] = useState("");
    const [keyword, setKeyword] = useState("");
    const [roomType, setRoomType] = useState("");
    const [status, setStatus] = useState("");
    const [page, setPage] = useState(1);
    const [reloadKey, setReloadKey] = useState(0);
    // null = closed; { service: null } = add; { service } = update.
    const [editor, setEditor] = useState(null);
    const [deactivating, setDeactivating] = useState(null);
    // The service whose treatment template is open ("Template buổi điều trị"), or null
    const [templating, setTemplating] = useState(null);
    // Service whose types are shown in the types popup.
    const [viewing, setViewing] = useState(null);

    const { loading, value: result } = useAsync(
        () => getServices({ keyword, roomType, status, page }),
        [keyword, roomType, status, page, reloadKey],
    );

    useEffect(() => {
        const nextKeyword = searchInput.trim();
        if (nextKeyword === keyword) return undefined;
        const timer = setTimeout(() => {
            setKeyword(nextKeyword);
            setPage(1);
        }, SEARCH_DELAY_MS);
        return () => clearTimeout(timer);
    }, [searchInput, keyword]);

    const data = result?.success ? result.data : null;
    const services = data?.items ?? [];
    const filtered = Boolean(keyword || roomType || status);
    const firstItem = data ? (data.page - 1) * data.pageSize + 1 : 0;

    const changeFilter = (setter) => (value) => {
        setter(value);
        setPage(1);
    };

    const clearFilters = () => {
        setSearchInput("");
        setKeyword("");
        setRoomType("");
        setStatus("");
        setPage(1);
    };

    const openCreate = () => setEditor({ service: null });
    const openEdit = (service) => setEditor({ service });

    // After a new service, clear the filters so it can be found (the list is sorted by code).
    // After an update, keep the filters and page so the edited row stays in view.
    const handleSaved = (message) => {
        const created = !editor?.service;
        setEditor(null);
        toast.success(message);
        setReloadKey((current) => current + 1);
        if (created) clearFilters();
    };

    const openDetail = (service) => setViewing(service);

    // Turning off asks for a confirmation first, so the Toggle stays on (return false) until the popup is saved.
    // Turning on happens straight away; false when it failed, so the Toggle flips back.
    const handleToggleActive = async (service, isActive) => {
        if (!isActive) {
            setDeactivating(service);
            return false;
        }
        const response = await activateService(service.id);
        if (!response.success) {
            toast.error(response.message);
            return false;
        }
        toast.success(response.message);
        setReloadKey((current) => current + 1);
        return true;
    };

    return (
        <div className="flex flex-col gap-5">
            <div className="page-header mb-0 items-center">
                <div>
                    <h1 className="page-title">Dịch vụ</h1>
                    <p className="page-description num" aria-live="polite">
                        {data ? `${data.totalItems} dịch vụ · bấm một dòng để xem các loại` : "\u00a0"}
                    </p>
                </div>
                <button type="button" className="btn btn-primary" onClick={openCreate}>
                    Thêm dịch vụ
                </button>
            </div>

            <FilterBar canClear={Boolean(filtered || searchInput)} onClear={clearFilters}>
                <SearchInput
                    id="service-search"
                    label="Tìm kiếm dịch vụ"
                    placeholder="Tìm theo mã, tên dịch vụ"
                    value={searchInput}
                    onChange={setSearchInput}
                    className={FILTER_SEARCH_CLASS}
                />
                <FilterSelect
                    className={FILTER_SELECT_CLASS}
                    id="service-room-type"
                    label="Loại phòng"
                    options={ROOM_TYPE_OPTIONS}
                    value={roomType}
                    onChange={changeFilter(setRoomType)}
                />
                <FilterSelect
                    className={FILTER_SELECT_CLASS}
                    id="service-status"
                    label="Trạng thái"
                    options={STATUS_OPTIONS}
                    value={status}
                    onChange={changeFilter(setStatus)}
                />
            </FilterBar>

            {!loading && result && !result.success && (
                <p role="alert" className="alert alert-danger">
                    {result.message || "Không tải được danh sách dịch vụ. Vui lòng thử lại sau."}
                </p>
            )}

            <div>
                <div className="table-wrap">
                    <table className="table table-stack" aria-busy={loading}>
                        <thead>
                            <tr>
                                <th scope="col">STT</th>
                                <th scope="col">Mã</th>
                                <th scope="col">Tên dịch vụ</th>
                                <th scope="col">Loại phòng yêu cầu</th>
                                <th scope="col" className="text-right">
                                    Giá tham khảo
                                </th>
                                <th scope="col">Thời lượng</th>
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
                                        {Array.from({ length: COLUMN_COUNT }, (_, cell) => (
                                            <td key={cell}>
                                                <div className="skeleton h-4 w-full max-w-32" />
                                            </td>
                                        ))}
                                    </tr>
                                ))}
                            {!loading && services.length === 0 && (
                                <tr>
                                    <td colSpan={COLUMN_COUNT}>
                                        <div className="empty-state">
                                            <Stethoscope className="empty-state-icon" aria-hidden="true" />
                                            <p className="empty-state-title">
                                                {filtered ? "Không tìm thấy dịch vụ phù hợp" : "Chưa có dịch vụ nào"}
                                            </p>
                                            <p className="empty-state-text">
                                                {filtered ? "Thử đổi từ khóa hoặc bộ lọc." : "Bấm “Thêm dịch vụ” để tạo dịch vụ đầu tiên."}
                                            </p>
                                        </div>
                                    </td>
                                </tr>
                            )}
                            {!loading &&
                                services.map((service, index) => (
                                    <ServiceRow
                                        key={service.id}
                                        index={firstItem + index}
                                        service={service}
                                        selected={viewing?.id === service.id}
                                        onOpen={openDetail}
                                        onEdit={openEdit}
                                        onEditTemplate={setTemplating}
                                        onToggleActive={handleToggleActive}
                                    />
                                ))}
                        </tbody>
                    </table>
                </div>
                {data?.totalItems > 0 && (
                    <div className="mt-4 flex justify-end">
                        <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} label="Phân trang danh sách dịch vụ" />
                    </div>
                )}
            </div>

            {editor && (
                <ServiceFormPopup
                    key={editor.service?.id ?? "new"}
                    service={editor.service}
                    onClose={() => setEditor(null)}
                    onSaved={handleSaved}
                />
            )}
            {viewing && (
                <ServiceTypesPopup
                    key={viewing.id}
                    service={viewing}
                    onClose={() => setViewing(null)}
                    onChanged={() => setReloadKey((current) => current + 1)}
                />
            )}
            {templating && (
                <SessionTemplatePopup
                    key={templating.id}
                    item={{ code: templating.code, name: templating.name, price: templating.basePrice, sessionTemplate: templating.sessionTemplate }}
                    save={(sessions) => saveSessionTemplate(templating.id, sessions)}
                    onClose={() => setTemplating(null)}
                    onSaved={(message) => {
                        setTemplating(null);
                        toast.success(message);
                        setReloadKey((current) => current + 1);
                    }}
                />
            )}
            {deactivating && (
                <DeactivateServicePopup
                    key={deactivating.id}
                    service={deactivating}
                    onClose={() => setDeactivating(null)}
                    onSaved={(message) => {
                        setDeactivating(null);
                        toast.success(message);
                        setReloadKey((current) => current + 1);
                    }}
                />
            )}
        </div>
    );
};

export default ServiceManagement;
