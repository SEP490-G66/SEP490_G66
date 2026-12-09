import { useEffect, useId, useState } from "react";
import Modal from "@/components/ui/Modal";
import { DialogActions } from "./shared";
import { useSubmit } from "./receptionUtils";
import { getLinkCandidates } from "@/services/receptionService";
import { dmy } from "@/utils/calendar";
import { PATIENT_LINK_TEXT as TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

const NEW = "new";

// A booking made without an account has a provisional record. At check-in the receptionist says whose visit it is:
// an existing record of the same phone (the patient came before), or a new record made from the booking.
const PatientLinkDialog = ({ appointment: a, onClose, onSubmit }) => {
    const groupId = useId();
    const [candidates, setCandidates] = useState(null);
    const [failed, setFailed] = useState(false);
    const [choice, setChoice] = useState(null);
    const [busy, submit] = useSubmit(onSubmit);

    useEffect(() => {
        let live = true;
        getLinkCandidates(a.id).then((result) => {
            if (!live) return;
            const list = result.success ? (result.data ?? []) : [];
            setFailed(!result.success);
            setCandidates(list);
            // The same name on the same phone is most likely the same person; otherwise a new record
            setChoice((current) => current ?? (list.find((c) => c.sameName)?.patientId ?? NEW));
        });
        return () => {
            live = false;
        };
    }, [a.id]);

    const handleSubmit = (event) => {
        event.preventDefault();
        if (busy || choice == null) return;
        submit({ linkPatientId: choice === NEW ? null : choice });
    };

    const options = [
        ...(candidates ?? []).map((c) => ({
            key: c.patientId,
            label: c.fullName,
            badge: c.sameName ? TEXT.SAME_NAME : null,
            hint: [c.patientCode, c.dateOfBirth && TEXT.BORN(dmy(c.dateOfBirth)), c.hasAccount && TEXT.HAS_ACCOUNT].filter(Boolean).join(" · "),
        })),
        { key: NEW, label: TEXT.CREATE_NEW(a.patientName), hint: TEXT.CREATE_NEW_HINT },
    ];

    return (
        <Modal title={TEXT.TITLE} description={TEXT.DESCRIPTION(a.patientName, a.patientPhoneNumber)} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-4 space-y-4">
                {candidates == null ? (
                    <p className="text-body-sm text-muted" role="status">
                        {TEXT.LOADING}
                    </p>
                ) : (
                    <fieldset className="field">
                        <legend className="label">{candidates.length ? TEXT.PICK : TEXT.NONE_FOUND}</legend>
                        {failed && <p className="help-text text-danger">{TEXT.LOAD_ERROR}</p>}
                        <div className="flex flex-col gap-2">
                            {options.map((o) => (
                                <label
                                    key={o.key}
                                    className={cx(
                                        "flex cursor-pointer items-start gap-3 rounded-lg border px-3 py-2.5",
                                        choice === o.key ? "border-primary bg-primary-softer" : "border-border-strong",
                                    )}
                                >
                                    <input type="radio" name={`${groupId}-link`} className="mt-1" checked={choice === o.key} onChange={() => setChoice(o.key)} />
                                    <span className="min-w-0 flex-1">
                                        <span className="block font-semibold text-ink">
                                            {o.label}
                                            {o.badge && <span className="badge badge-info ml-2 align-middle">{o.badge}</span>}
                                        </span>
                                        <span className="block text-caption text-muted">{o.hint}</span>
                                    </span>
                                </label>
                            ))}
                        </div>
                    </fieldset>
                )}
                <DialogActions
                    onClose={onClose}
                    closeLabel={TEXT.CLOSE}
                    submitLabel={TEXT.SUBMIT}
                    busy={busy}
                    closeDisabled={busy}
                    disabled={choice == null}
                />
            </form>
        </Modal>
    );
};

export default PatientLinkDialog;
