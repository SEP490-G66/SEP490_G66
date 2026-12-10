import { useId, useRef, useState } from "react";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";

const NOTE_MAX = 1000;

// "Duyệt kết quả chụp" with the doctor's note on what the pictures show (optional).
// subtitle: "YC000318 · X-quang toàn cảnh · Đỗ Mai Khanh". onConfirm receives the trimmed note. Focus starts on "Huỷ".
const ApproveResultDialog = ({ subtitle, busy = false, onConfirm, onClose }) => {
    const cancelRef = useRef(null);
    const noteId = useId();
    const [note, setNote] = useState("");

    return (
        <Modal title="Duyệt kết quả chụp" description={subtitle} onClose={onClose} closeDisabled={busy} initialFocusRef={cancelRef}>
            <div className="mt-4">
                <FormField id={noteId} label="Nhận xét kết quả chụp">
                    <textarea
                        id={noteId}
                        className="input"
                        maxLength={NOTE_MAX}
                        placeholder="Ví dụ: Sâu ngà răng 36, chưa tổn thương tuỷ."
                        value={note}
                        disabled={busy}
                        onChange={(event) => setNote(event.target.value)}
                    />
                </FormField>
            </div>
            <p className="mt-3 rounded-lg bg-surface-tint px-3 py-2.5 font-medium text-body">Kết quả và nhận xét được lưu vào hồ sơ bệnh án của bệnh nhân.</p>
            <div className="-mx-5 mt-5 flex flex-wrap justify-end gap-3 border-t border-border px-5 pt-4 sm:-mx-6 sm:px-6">
                <button ref={cancelRef} type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                    Huỷ
                </button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => onConfirm(note.trim())}>
                    {busy && <span className="btn-spinner" aria-hidden="true" />}
                    Duyệt kết quả
                </button>
            </div>
        </Modal>
    );
};

export default ApproveResultDialog;
