import { useRef, useState } from "react";
import Modal from "@/components/ui/Modal";
import { DialogActions, PriorityFields } from "./shared";
import { useSubmit } from "./receptionUtils";
import { PRIORITY } from "@/services/receptionService";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";

// Changes the priority of a patient waiting in a doctor's queue (BR: above normal needs a reason, staff only).
// row: the queue row ({ patientName, patientCode, priority, priorityReason }).
const QueuePriorityDialog = ({ row, onClose, onSubmit }) => {
    const [priority, setPriority] = useState(row.priority ?? PRIORITY.NORMAL);
    const [reason, setReason] = useState(row.priorityReason ?? "");
    const [tried, setTried] = useState(false);
    const [busy, submit] = useSubmit(onSubmit);
    const checkedRef = useRef(null);
    const trimmed = reason.trim();
    const reasonMissing = priority > PRIORITY.NORMAL && !trimmed;
    const unchanged = priority === (row.priority ?? PRIORITY.NORMAL) && (priority === PRIORITY.NORMAL || trimmed === (row.priorityReason ?? "").trim());

    return (
        <Modal title={TEXT.PRIORITY_TITLE} description={`${row.patientName} · ${row.patientCode}`} onClose={onClose} initialFocusRef={checkedRef} closeDisabled={busy}>
            <form
                noValidate
                className="mt-5 space-y-4"
                onSubmit={(event) => {
                    event.preventDefault();
                    setTried(true);
                    if (!busy && !reasonMissing && !unchanged) submit({ priority, reason: trimmed });
                }}
            >
                <PriorityFields priority={priority} setPriority={setPriority} reason={reason} setReason={setReason} idPrefix="queue-priority" checkedRef={checkedRef} />
                {tried && reasonMissing && (
                    <p role="alert" className="text-caption text-danger">
                        {TEXT.ERR_REASON_SHORT}
                    </p>
                )}
                <p className="text-sm text-muted">{unchanged ? TEXT.PRIORITY_SAME : TEXT.PRIORITY_NOTE}</p>
                <DialogActions onClose={onClose} closeLabel={TEXT.CLOSE} submitLabel={TEXT.PRIORITY_SUBMIT} busy={busy} closeDisabled={busy} disabled={unchanged} />
            </form>
        </Modal>
    );
};

export default QueuePriorityDialog;
