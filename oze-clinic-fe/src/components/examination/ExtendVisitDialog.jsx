import { useEffect, useId, useState } from "react";
import Modal from "@/components/ui/Modal";
import SegmentedControl from "@/components/ui/SegmentedControl";
import { checkExtension } from "@/services/examinationService";
import { GENERIC_ERROR_MESSAGE } from "@/utils/messages";

const REASON_MAX = 500;
const MINUTE_OPTIONS = [15, 30, 45, 60].map((minutes) => ({ value: minutes, label: `${minutes} phút` }));
const hm = (time) => (time ? String(time).slice(0, 5) : "");

// "Gia hạn" (BR-SCH-10): the doctor says how much longer the visit needs; the server works out the new end and whether
// the added time is in the shift and free (checking holds nothing), then onSubmit({ extraMinutes, reason }) saves it.
const ExtendVisitDialog = ({ appointmentId, patientName, slot, busy = false, onSubmit, onClose }) => {
    const reasonId = useId();
    const [extraMinutes, setExtraMinutes] = useState(null);
    // The answer for one number of minutes; while the minutes picked have none yet, it is loading
    const [check, setCheck] = useState({ minutes: null, ok: false, data: null, message: null });
    const [reason, setReason] = useState("");
    const [error, setError] = useState(null);

    useEffect(() => {
        if (!extraMinutes) return undefined;
        let active = true;
        checkExtension(appointmentId, extraMinutes).then((response) => {
            if (!active) return;
            setCheck({ minutes: extraMinutes, ok: response.success, data: response.success ? response.data : null, message: response.message });
        });
        return () => {
            active = false;
        };
    }, [appointmentId, extraMinutes]);

    const current = Boolean(extraMinutes) && check.minutes === extraMinutes;
    const loading = Boolean(extraMinutes) && !current;
    const data = current && check.ok ? check.data : null;
    const canSave = Boolean(data?.needed && data?.canExtend);

    const submit = (event) => {
        event.preventDefault();
        if (!canSave) return;
        if (!reason.trim()) {
            setError("Nhập lý do gia hạn.");
            return;
        }
        onSubmit({ extraMinutes, reason: reason.trim() });
    };

    const checks = data?.needed && data.newEnd
        ? [
              [data.withinShift, `Trong ca làm việc${data.shiftEnd ? ` (đến ${hm(data.shiftEnd)})` : ""}`],
              [
                  !data.conflictStart,
                  data.conflictStart
                      ? `Khung ${hm(data.currentEnd)}–${hm(data.newEnd)} trùng lịch ${hm(data.conflictStart)}${data.conflictPatientName ? ` của ${data.conflictPatientName}` : ""}`
                      : `Khung ${hm(data.currentEnd)}–${hm(data.newEnd)} không có lịch khác của bác sĩ`,
              ],
              [!data.patientOverlap, data.patientOverlap ? "Bệnh nhân có lịch khác trong khoảng này" : "Bệnh nhân không có lịch khác trong khoảng này"],
          ]
        : [];

    return (
        <Modal title="Gia hạn lượt khám" description={`${patientName} · giờ hẹn ${slot}`} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={submit} className="flex flex-col gap-4">
                <div className="field">
                    <span className="label">Cần thêm khoảng</span>
                    <SegmentedControl label="Cần thêm khoảng" options={MINUTE_OPTIONS} value={extraMinutes} onChange={setExtraMinutes} />
                </div>

                {loading && <p className="text-body-sm text-muted">Đang kiểm tra…</p>}
                {current && !check.ok && (
                    <p role="alert" className="error-text">
                        {check.message ?? GENERIC_ERROR_MESSAGE}
                    </p>
                )}
                {data && !data.needed && (
                    <p className="alert alert-success block">
                        Dự kiến xong lúc <b className="num">{hm(data.plannedFinish)}</b>, vẫn trong giờ giữ chỗ đến {hm(data.currentEnd)}. Không cần gia hạn: làm
                        tiếp trong lượt khám này.
                    </p>
                )}
                {data?.needed && (
                    <div className="flex flex-col gap-2">
                        <span className="label">Kiểm tra</span>
                        <ul className="flex flex-col gap-1 text-body-sm">
                            {checks.map(([ok, text]) => (
                                <li key={text} className="flex gap-2">
                                    <span aria-hidden="true" className={ok ? "font-bold text-success" : "font-bold text-danger"}>
                                        {ok ? "✓" : "✕"}
                                    </span>
                                    <span>
                                        <span className="sr-only">{ok ? "Đạt: " : "Không đạt: "}</span>
                                        {text}
                                    </span>
                                </li>
                            ))}
                        </ul>
                        {canSave ? (
                            <p className="alert alert-success block">
                                Dự kiến xong lúc <b className="num">{hm(data.plannedFinish)}</b>. Giữ chỗ đến <b className="num">{hm(data.newEnd)}</b> (làm tròn theo
                                khung giờ).
                            </p>
                        ) : (
                            <p role="alert" className="alert alert-danger block">
                                Không gia hạn được. Hẹn buổi điều trị khác cho phần còn lại, hoặc để lễ tân chuyển bệnh nhân đang chờ sang bác sĩ khác nếu họ đồng
                                ý.
                            </p>
                        )}
                    </div>
                )}

                {canSave && (
                    <div className="field">
                        <label htmlFor={reasonId} className="label label-required">
                            Lý do
                        </label>
                        <textarea
                            id={reasonId}
                            rows={2}
                            maxLength={REASON_MAX}
                            className="input h-auto min-h-16 py-2"
                            aria-invalid={error ? true : undefined}
                            value={reason}
                            onChange={(event) => {
                                setReason(event.target.value);
                                setError(null);
                            }}
                        />
                        {error && <p className="error-text">{error}</p>}
                    </div>
                )}

                <div className="modal-actions -mx-6 mt-1 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={busy || !canSave}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Gia hạn
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default ExtendVisitDialog;
