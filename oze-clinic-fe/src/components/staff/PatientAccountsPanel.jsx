import { useEffect, useState } from "react";
import { Eye, Lock, LockOpen, UserRound } from "lucide-react";
import { toast } from "react-toastify";
import LockPatientAccountPopup from "@/components/popup/patientAccount/LockPatientAccountPopup";
import PatientAccountDetailPopup from "@/components/popup/patientAccount/PatientAccountDetailPopup";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import Pagination from "@/components/ui/Pagination";
import PersonCell from "@/components/ui/PersonCell";
import SearchInput from "@/components/ui/SearchInput";
import StatusBadge from "@/components/ui/StatusBadge";
import useAsync from "@/hooks/useAsync";
import { getPatientAccounts, unlockPatientAccount } from "@/services/patientAccountService";
import { cx } from "@/utils/cx";
import { formatPhone } from "@/utils/format";
import { ACCOUNT_STATUSES, ACCOUNT_STATUS_LABELS, ACCOUNT_STATUS_OPTIONS } from "@/utils/constants/staff";

const SEARCH_DELAY_MS = 300;
const SKELETON_ROW_COUNT = 5;
const COLUMN_COUNT = 6;
const ACTION_CLASS = "btn btn-secondary btn-icon size-8";

const PatientAccountRow = ({ account, onView, onLock, onUnlock }) => {
    const locked = account.status === ACCOUNT_STATUSES.LOCKED;
    return (
        <tr>
            <td data-primary className="min-w-56">
                <PersonCell name={account.fullName} detail={account.patientCode || account.email || "Chưa có hồ sơ bệnh nhân"} />
            </td>
            <td data-label="Số điện thoại" className="num whitespace-nowrap">
                {account.phone ? formatPhone(account.phone) : <span className="text-muted">—</span>}
            </td>
            <td data-label="Người thân" className="num">
                {account.dependentCount}
            </td>
            <td data-label="Lịch sắp tới" className="num">
                {account.upcomingAppointmentCount}
            </td>
            <td data-label="Trạng thái">
                <StatusBadge status={account.status} labels={ACCOUNT_STATUS_LABELS} />
            </td>
            <td data-actions>
                <div className="flex items-center justify-end gap-2">
                    <button type="button" className={ACTION_CLASS} aria-label={`Xem ${account.fullName}`} title="Xem chi tiết" onClick={() => onView(account)}>
                        <Eye className="size-4" aria-hidden="true" />
                    </button>
                    <button
                        type="button"
                        className={cx(ACTION_CLASS, locked ? "text-success" : "text-danger")}
                        aria-label={`${locked ? "Mở khoá" : "Khoá"} tài khoản ${account.fullName}`}
                        title={locked ? "Mở khoá tài khoản" : "Khoá tài khoản"}
                        onClick={() => (locked ? onUnlock(account) : onLock(account))}
                    >
                        {locked ? <LockOpen className="size-4" aria-hidden="true" /> : <Lock className="size-4" aria-hidden="true" />}
                    </button>
                </div>
            </td>
        </tr>
    );
};

// "Tài khoản bệnh nhân" tab: patient sign-in accounts (dependents have none, they show in the account detail).
const PatientAccountsPanel = () => {
    const [searchInput, setSearchInput] = useState("");
    const [keyword, setKeyword] = useState("");
    const [status, setStatus] = useState("");
    const [page, setPage] = useState(1);
    const [reloadKey, setReloadKey] = useState(0);
    // null = closed; { kind: "detail" | "lock", account }
    const [dialog, setDialog] = useState(null);

    const { loading, value: result } = useAsync(() => getPatientAccounts({ keyword, status, page }), [keyword, status, page, reloadKey]);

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
    const accounts = data?.items ?? [];
    const filtered = Boolean(keyword || status);

    const clearFilters = () => {
        setSearchInput("");
        setKeyword("");
        setStatus("");
        setPage(1);
    };

    const reload = (message) => {
        toast.success(message);
        setReloadKey((current) => current + 1);
    };

    const handleLocked = (message) => {
        setDialog(null);
        reload(message);
    };

    const handleUnlock = async (account) => {
        const response = await unlockPatientAccount(account.id);
        if (!response.success) {
            toast.error(response.message);
            return;
        }
        setDialog(null);
        reload(response.message);
    };

    return (
        <div className="flex flex-col gap-6">
            <FilterBar canClear={Boolean(filtered || searchInput)} onClear={clearFilters}>
                <SearchInput
                    id="patient-account-search"
                    label="Tìm tài khoản bệnh nhân"
                    placeholder="Tìm theo tên, mã BN, email, SĐT"
                    value={searchInput}
                    onChange={setSearchInput}
                    className={FILTER_SEARCH_CLASS}
                />
                <FilterSelect
                    className={FILTER_SELECT_CLASS}
                    id="patient-account-status"
                    label="Trạng thái"
                    options={ACCOUNT_STATUS_OPTIONS}
                    value={status}
                    onChange={(value) => {
                        setStatus(value);
                        setPage(1);
                    }}
                />
            </FilterBar>

            {result && !result.success && (
                <p role="alert" className="alert alert-danger">
                    {result.message}
                </p>
            )}

            <div>
                <div className="table-wrap">
                    <table className="table table-stack" aria-busy={loading}>
                        <thead>
                            <tr>
                                <th scope="col">Bệnh nhân</th>
                                <th scope="col">Số điện thoại</th>
                                <th scope="col">Người thân</th>
                                <th scope="col">Lịch sắp tới</th>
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
                            {!loading && accounts.length === 0 && (
                                <tr>
                                    <td colSpan={COLUMN_COUNT}>
                                        <div className="empty-state">
                                            <UserRound className="empty-state-icon" aria-hidden="true" />
                                            <p className="empty-state-title">{filtered ? "Không tìm thấy tài khoản phù hợp" : "Chưa có tài khoản bệnh nhân nào"}</p>
                                            {filtered && <p className="empty-state-text">Thử đổi từ khóa hoặc bộ lọc.</p>}
                                        </div>
                                    </td>
                                </tr>
                            )}
                            {!loading &&
                                accounts.map((account) => (
                                    <PatientAccountRow
                                        key={account.id}
                                        account={account}
                                        onView={(item) => setDialog({ kind: "detail", account: item })}
                                        onLock={(item) => setDialog({ kind: "lock", account: item })}
                                        onUnlock={handleUnlock}
                                    />
                                ))}
                        </tbody>
                    </table>
                </div>
                {data?.totalItems > 0 && (
                    <div className="mt-4 flex justify-end">
                        <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} label="Phân trang danh sách tài khoản bệnh nhân" />
                    </div>
                )}
            </div>

            {dialog?.kind === "detail" && (
                <PatientAccountDetailPopup
                    account={dialog.account}
                    onClose={() => setDialog(null)}
                    onLock={(account) => setDialog({ kind: "lock", account })}
                    onUnlock={handleUnlock}
                />
            )}
            {dialog?.kind === "lock" && <LockPatientAccountPopup account={dialog.account} onClose={() => setDialog(null)} onSaved={handleLocked} />}
        </div>
    );
};

export default PatientAccountsPanel;
