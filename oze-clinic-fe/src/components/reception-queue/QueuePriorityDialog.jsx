import { useState } from "react";
import Modal from "@/components/ui/Modal";
import { DialogActions } from "@/components/reception/shared";
import { useSubmit } from "@/components/reception/receptionUtils";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

const REASON_MAX = 500;

// The receptionist moves a patient waiting in a queue to Thường / Ưu tiên / Khẩn cấp. The reason is always required.
// row: the queue board row (patientName, number, priority, priorityReason); onSubmit({ priority, reason })
const QueuePriorityDialog = ({ row, onClose, onSubmit }) => {
    const [priority, setPriority] = useState(row.priority ?? 0);
    const [reason, setReason] = useState("");
    const [tried, setTried] = useState(false);
    const [busy, submit] = useSubmit(onSubmit);
    const reasonMissing = !reason.trim();

    return (
        <Modal title={TEXT.PRIORITY_TITLE} description={TEXT.PRIORITY_DESCRIPTION(row.patientName, row.number)} onClose={onClose} closeDisabled={busy}>
            <form
                noValidate
                className="mt-5 space-y-4"
                onSubmit={(event) => {
                    event.preventDefault();
                    setTried(true);
                    if (!busy && !reasonMissing) submit({ priority, reason: reason.trim() });
                }}
            >
                <fieldset className="field">
                    <legend className="label">{TEXT.PRIORITY_LEVEL}</legend>
                    <div className="grid gap-2">
                        {TEXT.PRIORITY_LEVELS.map((level) => (
                            <label
                                key={level.value}
                                className={cx(
                                    "flex cursor-pointer items-center gap-3 rounded-md border px-3 py-2",
                                    priority === level.value ? "border-primary bg-primary-soft" : "border-border",
                                )}
                            >
                                <input type="radio" name="queue-priority-level" checked={priority === level.value} onChange={() => setPriority(level.value)} />
                                <span className="min-w-0 flex-1">
                                    <b className="block text-ink">{level.label}</b>
                                    <small className="block text-caption text-muted">{level.hint}</small>
                                </span>
                            </label>
                        ))}
                    </div>
                </fieldset>
                <div className="field">
                    <label className="label label-required" htmlFor="queue-priority-reason">
                        {TEXT.PRIORITY_REASON}
                    </label>
                    <textarea
                        id="queue-priority-reason"
                        className="input min-h-20"
                        maxLength={REASON_MAX}
                        value={reason}
                        placeholder={TEXT.PRIORITY_REASON_PLACEHOLDER}
                        onChange={(e) => setReason(e.target.value)}
                        aria-required="true"
                        aria-invalid={tried && reasonMissing}
                        aria-describedby="queue-priority-reason-hint"
                    />
                    <p id="queue-priority-reason-hint" className={cx("text-caption", tried && reasonMissing ? "text-danger" : "text-muted")}>
                        {tried && reasonMissing ? TEXT.ERR_REASON_SHORT : TEXT.PRIORITY_REASON_HINT}
                    </p>
                </div>
                <p className="text-sm text-muted">{TEXT.PRIORITY_NOTE}</p>
                <DialogActions onClose={onClose} closeLabel={TEXT.CLOSE} submitLabel={TEXT.PRIORITY_SUBMIT} busy={busy} closeDisabled={busy} />
            </form>
        </Modal>
    );
};

export default QueuePriorityDialog;
