import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Eye, Lock, LockOpen, Pencil, Users } from "lucide-react";
import { toast } from "react-toastify";
import AppointmentTabs from "@/components/appointment/AppointmentTabs";
import LockAccountPopup from "@/components/popup/staff/LockAccountPopup";
import StaffDetailPopup from "@/components/popup/staff/StaffDetailPopup";
import StaffFormPopup from "@/components/popup/staff/StaffFormPopup";
import PatientAccountsPanel from "@/components/staff/PatientAccountsPanel";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import Pagination from "@/components/ui/Pagination";
import PersonCell from "@/components/ui/PersonCell";
import SearchInput from "@/components/ui/SearchInput";
import StatusBadge from "@/components/ui/StatusBadge";
import useAsync from "@/hooks/useAsync";
import { getStaffAccounts, unlockStaffAccount } from "@/services/staffService";
import { cx } from "@/utils/cx";
import { formatPhone } from "@/utils/format";
import { ACCOUNT_STATUSES, ACCOUNT_STATUS_LABELS, ACCOUNT_STATUS_OPTIONS, STAFF_ROLE_OPTIONS, staffRoleLabel } from "@/utils/constants/staff";

const SEARCH_DELAY_MS = 300;
const SKELETON_ROW_COUNT = 5;
const COLUMN_COUNT = 5;
const ACTION_CLASS = "btn btn-secondary btn-icon size-8";
const TITLE_ID = "staff-page-title";
const TAB_PARAM = "tab";
const TAB = { STAFF: "staff", PATIENTS: "patients" };
const TABS = [
    { key: TAB.STAFF, label: "Nhân sự phòng khám" },
    { key: TAB.PATIENTS, label: "Tài khoản bệnh nhân" },
];

const StaffRow = ({ member, onView, onEdit, onLock, onUnlock }) => {
    const locked = member.status === ACCOUNT_STATUSES.LOCKED;

    return (
        <tr>
            <td data-primary className="min-w-56">
                <PersonCell name={member.fullName} detail={member.email} />
            </td>
            <td data-label="Vai trò">
                <span className="chip-queue whitespace-nowrap">{staffRoleLabel(member.role)}</span>
            </td>
            <td data-label="Số điện thoại" className="num whitespace-nowrap">
                {formatPhone(member.phone)}
            </td>
            <td data-label="Trạng thái">
                <StatusBadge status={member.status} labels={ACCOUNT_STATUS_LABELS} />
            </td>
            <td data-actions>
                <div className="flex items-center justify-end gap-2">
                    <button type="button" className={ACTION_CLASS} aria-label={`Xem ${member.fullName}`} title="Xem chi tiết" onClick={() => onView(member)}>
                        <Eye className="size-4" aria-hidden="true" />
                    </button>
                    <button type="button" className={ACTION_CLASS} aria-label={`Chỉnh sửa ${member.fullName}`} title="Chỉnh sửa" onClick={() => onEdit(member)}>
                        <Pencil className="size-4" aria-hidden="true" />
                    </button>
                    <button
                        type="button"
                        className={cx(ACTION_CLASS, locked ? "text-success" : "text-danger")}
                        aria-label={`${locked ? "Mở khoá" : "Khoá"} tài khoản ${member.fullName}`}
                        title={locked ? "Mở khoá tài khoản" : "Khoá tài khoản"}
                        onClick={() => (locked ? onUnlock(member) : onLock(member))}
                    >
                        {locked ? <LockOpen className="size-4" aria-hidden="true" /> : <Lock className="size-4" aria-hidden="true" />}
                    </button>
                </div>
            </td>
        </tr>
    );
};

// "Nhân sự phòng khám" tab. The "Tạo tài khoản" button sits in the page header: creating / onCreateClose open and
// close the create form from there.
const StaffAccountsPanel = ({ creating, onCreateClose }) => {
    const [searchInput, setSearchInput] = useState("");
    const [keyword, setKeyword] = useState("");
    const [role, setRole] = useState("");
    const [status, setStatus] = useState("");
    const [page, setPage] = useState(1);
    const [reloadKey, setReloadKey] = useState(0);
    // null = closed; { kind: "form" | "detail" | "lock", member } (the create form is the creating prop)
    const [dialog, setDialog] = useState(null);

    const { loading, value: result } = useAsync(() => getStaffAccounts({ keyword, role, status, page }), [keyword, role, status, page, reloadKey]);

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
    const staff = data?.items ?? [];
    const filtered = Boolean(keyword || role || status);

    const changeFilter = (setter) => (value) => {
        setter(value);
        setPage(1);
    };

    const clearFilters = () => {
        setSearchInput("");
        setKeyword("");
        setRole("");
        setStatus("");
        setPage(1);
    };

    const openView = (member) => setDialog({ kind: "detail", member });
    const openEdit = (member) => setDialog({ kind: "form", member });
    const openLock = (member) => setDialog({ kind: "lock", member });
    const closeDialog = () => setDialog(null);

    const reload = (message) => {
        toast.success(message);
        setReloadKey((current) => current + 1);
    };

    // A new account goes to the top of the list, so show page 1 without filters.
    // After an update or lock, keep the filters and page so the row stays in view.
    const handleSaved = (message) => {
        setDialog(null);
        reload(message);
    };

    const handleCreated = (message) => {
        onCreateClose();
        reload(message);
        setSearchInput("");
        setKeyword("");
        setRole("");
        setStatus("");
        setPage(1);
    };

    const handleUnlock = async (member) => {
        const response = await unlockStaffAccount(member.id);
        if (!response.success) {
            toast.error(response.message);
            return;
        }
        reload(response.message);
    };

    return (
        <div className="flex flex-col gap-6">
            <FilterBar
                canClear={Boolean(filtered || searchInput)}
                onClear={clearFilters}
            >
                <SearchInput
                    id="staff-search"
                    label="Tìm nhân viên"
                    placeholder="Tìm theo tên, email, SĐT"
                    value={searchInput}
                    onChange={setSearchInput}
                    className={FILTER_SEARCH_CLASS}
                />
                <FilterSelect
                    id="staff-role"
                    label="Vai trò"
                    options={STAFF_ROLE_OPTIONS}
                    value={role}
                    onChange={changeFilter(setRole)}
                    className={FILTER_SELECT_CLASS}
                />
                <FilterSelect
                    className={FILTER_SELECT_CLASS}
                    id="staff-status"
                    label="Trạng thái"
                    options={ACCOUNT_STATUS_OPTIONS}
                    value={status}
                    onChange={changeFilter(setStatus)}
                />
            </FilterBar>

            <div>
                <div className="table-wrap">
                    <table className="table table-stack" aria-busy={loading}>
                        <thead>
                            <tr>
                                <th scope="col">Nhân viên</th>
                                <th scope="col">Vai trò</th>
                                <th scope="col">Số điện thoại</th>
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
                            {!loading && staff.length === 0 && (
                                <tr>
                                    <td colSpan={COLUMN_COUNT}>
                                        <div className="empty-state">
                                            <Users className="empty-state-icon" aria-hidden="true" />
                                            <p className="empty-state-title">
                                                {filtered ? "Không tìm thấy nhân viên phù hợp" : "Chưa có tài khoản nhân viên nào"}
                                            </p>
                                            <p className="empty-state-text">
                                                {filtered ? "Thử đổi từ khóa hoặc bộ lọc." : "Bấm “Tạo tài khoản” để thêm nhân viên đầu tiên."}
                                            </p>
                                        </div>
                                    </td>
                                </tr>
                            )}
                            {!loading &&
                                staff.map((member) => (
                                    <StaffRow key={member.id} member={member} onView={openView} onEdit={openEdit} onLock={openLock} onUnlock={handleUnlock} />
                                ))}
                        </tbody>
                    </table>
                </div>
                {data?.totalItems > 0 && (
                    <div className="mt-4 flex justify-end">
                        <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} label="Phân trang danh sách nhân viên" />
                    </div>
                )}
            </div>

            {creating && <StaffFormPopup key="new" member={null} onClose={onCreateClose} onSaved={handleCreated} />}
            {dialog?.kind === "form" && <StaffFormPopup key={dialog.member.id} member={dialog.member} onClose={closeDialog} onSaved={handleSaved} />}
            {dialog?.kind === "detail" && <StaffDetailPopup member={dialog.member} onClose={closeDialog} onEdit={openEdit} />}
            {dialog?.kind === "lock" && <LockAccountPopup member={dialog.member} onClose={closeDialog} onSaved={handleSaved} />}
        </div>
    );
};

const StaffManagement = () => {
    const [searchParams, setSearchParams] = useSearchParams();
    const tab = searchParams.get(TAB_PARAM) === TAB.PATIENTS ? TAB.PATIENTS : TAB.STAFF;
    const [creating, setCreating] = useState(false);

    const selectTab = (key) => setSearchParams(key === TAB.STAFF ? {} : { [TAB_PARAM]: key }, { replace: true });

    return (
        <div className="flex flex-col gap-6">
            <div className="page-header mb-0 items-center">
                <h1 id={TITLE_ID} className="page-title">
                    Tài khoản &amp; nhân sự
                </h1>
                {tab === TAB.STAFF && (
                    <button type="button" className="btn btn-primary" onClick={() => setCreating(true)}>
                        Tạo tài khoản
                    </button>
                )}
            </div>
            <div>
                <AppointmentTabs tabs={TABS} selected={tab} onSelect={selectTab} labelledBy={TITLE_ID} idPrefix="accounts" />
                <div id="accounts-panel" role="tabpanel" aria-labelledby={`accounts-tab-${tab}`} className="mt-6">
                    {tab === TAB.STAFF ? <StaffAccountsPanel creating={creating} onCreateClose={() => setCreating(false)} /> : <PatientAccountsPanel />}
                </div>
            </div>
        </div>
    );
};

export default StaffManagement;
