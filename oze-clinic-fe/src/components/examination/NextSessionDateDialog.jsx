import { useRef } from "react";
import Modal from "@/components/ui/Modal";

// Before today's session is completed: the service's next session has no planned date yet, so the session is not completed;
// the doctor adds the date in the plan first. next: { number, title }. onEditPlan opens "Phương án điều trị".
const NextSessionDateDialog = ({ next, onEditPlan, onClose }) => {
    const cancelRef = useRef(null);
    return (
        <Modal title="Buổi sau chưa có ngày dự kiến" description={`Buổi ${next.number}: ${next.title}`} onClose={onClose} initialFocusRef={cancelRef}>
            <p className="mt-4 text-body-sm text-body">Bổ sung ngày dự kiến cho buổi này trong phương án điều trị rồi mới hoàn thành buổi hôm nay.</p>
            <div className="modal-actions -mx-6 mt-5 border-t border-border px-6 pt-4">
                <button ref={cancelRef} type="button" className="btn btn-secondary" onClick={onClose}>
                    Quay lại
                </button>
                <button type="button" className="btn btn-primary" onClick={onEditPlan}>
                    Sửa phương án
                </button>
            </div>
        </Modal>
    );
};

export default NextSessionDateDialog;
