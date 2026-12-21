import { Lock, LockOpen } from "lucide-react";
import Avatar from "@/components/ui/Avatar";
import Modal from "@/components/ui/Modal";
import StatusBadge from "@/components/ui/StatusBadge";
import useAsync from "@/hooks/useAsync";
import { getPatientAccount } from "@/services/patientAccountService";
import { formatDate, formatPhone } from "@/utils/format";
import { DEPENDENT_TEXT } from "@/utils/messages";
import { ACCOUNT_STATUSES, ACCOUNT_STATUS_LABELS } from "@/utils/constants/staff";

const GENDERS = { Male: "Nam", Female: "Nữ", Other: "Khác" };

const Empty = () => <span className="text-muted">—</span>;

const DetailItem = ({ label, className, children }) => (
    <div className={className}>
        <dt className="text-caption text-muted">{label}</dt>
        <dd className="mt-1 text-body-sm text-ink">{children}</dd>
    </div>
);

const formatCreatedAt = (value) => (value ? new Date(value).toLocaleDateString("vi-VN", { timeZone: "Asia/Ho_Chi_Minh" }) : "");

// "Chi tiết tài khoản bệnh nhân", read only: the account, its own patient record and the dependents it manages.
// Medical records stay out of this page. onLock / onUnlock open the lock confirmation or unlock right away.
const PatientAccountDetailPopup = ({ account: row, onClose, onLock, onUnlock }) => {
    const { loading, value } = useAsync(() => getPatientAccount(row.id), [row.id]);
    const account = value?.success ? value.data : row;
    const locked = account.status === ACCOUNT_STATUSES.LOCKED;
    const failed = value && !value.success;

    return (
        <Modal title="Chi tiết tài khoản bệnh nhân" size="md" onClose={onClose}>
            <div className="mt-5 flex items-center gap-4 rounded-lg bg-surface-tint p-4">
                <Avatar fullName={account.fullName} size="lg" className="avatar-soft size-12 text-heading-3" />
                <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                        <p className="truncate text-heading-3 text-ink">{account.fullName}</p>
                        <StatusBadge status={account.status} labels={ACCOUNT_STATUS_LABELS} />
                    </div>
                    <p className="num mt-1 text-body-sm font-semibold text-primary">{account.patientCode || "Chưa có hồ sơ bệnh nhân"}</p>
                </div>
            </div>

            {failed && (
                <p role="alert" className="alert alert-danger mt-4">
                    {value.message}
                </p>
            )}

            <dl className="mt-5 grid grid-cols-1 gap-x-6 gap-y-4 sm:grid-cols-2" aria-busy={loading}>
                <DetailItem label="Số điện thoại">
                    {account.phone ? (
                        <span className="num">
                            {formatPhone(account.phone)}
                            <span className={account.phoneConfirmed ? "text-success" : "text-muted"}> · {account.phoneConfirmed ? "đã xác minh" : "chưa xác minh"}</span>
                        </span>
                    ) : (
                        <Empty />
                    )}
                </DetailItem>
                <DetailItem label="Email">{account.email || <Empty />}</DetailItem>
                <DetailItem label="Đăng ký bằng">{account.usesGoogle ? "Google" : "Số điện thoại và mật khẩu"}</DetailItem>
                <DetailItem label="Ngày tạo tài khoản">
                    <span className="num">{formatCreatedAt(account.createdAt) || <Empty />}</span>
                </DetailItem>
                <DetailItem label="Ngày sinh">
                    <span className="num">{formatDate(account.dateOfBirth) || <Empty />}</span>
                </DetailItem>
                <DetailItem label="Giới tính">{GENDERS[account.gender] ?? <Empty />}</DetailItem>
                <DetailItem label="Địa chỉ" className="sm:col-span-2">
                    {account.address || <Empty />}
                </DetailItem>
                <DetailItem label="Lịch hẹn sắp tới" className="sm:col-span-2">
                    <span className="num">{account.upcomingAppointmentCount}</span> lịch (của tài khoản và người thân)
                </DetailItem>
            </dl>

            <section className="mt-5" aria-labelledby="patient-account-dependents">
                <h3 id="patient-account-dependents" className="text-label text-ink">
                    Người thân <span className="num text-muted">({account.dependents?.length ?? account.dependentCount})</span>
                </h3>
                {account.dependents?.length > 0 ? (
                    <ul className="mt-2 divide-y divide-border rounded-lg border border-border">
                        {account.dependents.map((dependent) => (
                            <li key={dependent.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-body-sm">
                                <span>
                                    <span className="font-semibold text-ink">{dependent.fullName}</span>
                                    <span className="text-muted"> · {DEPENDENT_TEXT.RELATIONSHIPS[dependent.relationship] ?? dependent.relationship ?? "—"}</span>
                                </span>
                                <span className="num text-caption text-muted">
                                    {[dependent.patientCode, dependent.dateOfBirth && `NS ${formatDate(dependent.dateOfBirth)}`].filter(Boolean).join(" · ")}
                                </span>
                            </li>
                        ))}
                    </ul>
                ) : (
                    <p className="mt-2 text-body-sm text-muted">{loading ? "Đang tải…" : "Chưa có người thân."}</p>
                )}
            </section>

            <div className="modal-actions -mx-6 mt-5 border-t border-border px-6 pt-4">
                <button type="button" className="btn btn-secondary" onClick={onClose}>
                    Đóng
                </button>
                {locked ? (
                    <button type="button" className="btn btn-primary" onClick={() => onUnlock(account)}>
                        <LockOpen className="size-4" aria-hidden="true" />
                        Mở khoá tài khoản
                    </button>
                ) : (
                    <button type="button" className="btn btn-danger" onClick={() => onLock(account)}>
                        <Lock className="size-4" aria-hidden="true" />
                        Khoá tài khoản
                    </button>
                )}
            </div>
        </Modal>
    );
};

export default PatientAccountDetailPopup;
