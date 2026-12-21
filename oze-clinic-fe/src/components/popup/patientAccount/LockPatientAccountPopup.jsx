import { useState } from "react";
import { AlertTriangle, CalendarClock } from "lucide-react";
import Modal from "@/components/ui/Modal";
import { lockPatientAccount } from "@/services/patientAccountService";

// "Khoá tài khoản bệnh nhân" confirmation. Locking only stops the sign-in: upcoming appointments are kept and served
// at the desk, so the manager is warned about them instead of being stopped. onSaved(message) runs after a lock.
const LockPatientAccountPopup = ({ account, onClose, onSaved }) => {
    const [error, setError] = useState(null);
    const [saving, setSaving] = useState(false);
    const upcoming = account.upcomingAppointmentCount ?? 0;

    const handleConfirm = async () => {
        setSaving(true);
        setError(null);
        const response = await lockPatientAccount(account.id);
        setSaving(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        onSaved(response.message);
    };

    return (
        <Modal
            title="Khoá tài khoản bệnh nhân"
            description={[account.fullName, account.patientCode].filter(Boolean).join(" · ")}
            onClose={onClose}
            closeDisabled={saving}
        >
            <div className="mt-6 flex flex-col gap-4">
                {error && (
                    <p role="alert" className="alert alert-danger">
                        {error}
                    </p>
                )}
                {upcoming > 0 && (
                    <div role="status" className="alert alert-danger border-0">
                        <CalendarClock className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                        <div>
                            <p className="alert-title">Bệnh nhân đang có {upcoming} lịch hẹn sắp tới</p>
                            <p className="mt-1 text-body">
                                Lịch hẹn của tài khoản và người thân vẫn được giữ; lễ tân vẫn tiếp nhận tại quầy. Bệnh nhân sẽ không tự xem, đổi
                                hay huỷ được các lịch này cho tới khi được mở khoá.
                            </p>
                        </div>
                    </div>
                )}
                <div className="alert alert-warning border-0">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                    <div>
                        <p className="alert-title">Ảnh hưởng khi khoá</p>
                        <ul className="mt-2 flex list-disc flex-col gap-1.5 pl-4 text-body">
                            <li>Bệnh nhân không thể đăng nhập (kể cả bằng Google), các phiên đang đăng nhập bị kết thúc ngay.</li>
                            <li>Hồ sơ, bệnh án, hoá đơn và người thân vẫn được lưu; có thể mở khoá lại bất cứ lúc nào.</li>
                        </ul>
                    </div>
                </div>

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="button" className="btn btn-danger" disabled={saving} onClick={handleConfirm}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        Khoá tài khoản
                    </button>
                </div>
            </div>
        </Modal>
    );
};

export default LockPatientAccountPopup;
