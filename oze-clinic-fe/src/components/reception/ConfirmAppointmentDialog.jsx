import Modal from "@/components/ui/Modal";
import { DialogActions } from "./shared";
import { phoneText, useSubmit } from "./receptionUtils";
import { longDate } from "@/utils/confirmAppointments";
import { slotOf } from "@/utils/checkIn";
import { formatDate } from "@/utils/format";
import { CONFIRM_TEXT as TEXT } from "@/utils/messages";

const GENDERS = { Male: "Nam", Female: "Nữ", Other: "Khác" };

// What the patient gave when booking, to check on the phone before confirming. A field not given is left out.
const PatientDetails = ({ appointment: a }) => {
    const rows = [
        ["Giới tính", GENDERS[a.patientGender] ?? a.patientGender],
        ["Ngày sinh", a.patientDateOfBirth && formatDate(a.patientDateOfBirth)],
        ["Email", a.patientEmail],
        ["Địa chỉ", a.patientAddress],
        // Booked by an account holder for a family member: the phone shown is the holder's
        ["Người đặt", a.managedByName],
        ["Ghi chú", a.notes?.trim()],
    ].filter(([, value]) => value);
    if (!rows.length) return null;
    return (
        <dl className="mt-4 grid grid-cols-[6.5rem_1fr] gap-x-3 gap-y-1.5 rounded-[10px] bg-surface-tint px-3.5 py-3 text-body-sm">
            {rows.map(([label, value]) => (
                <div key={label} className="contents">
                    <dt className="text-muted">{label}</dt>
                    <dd className="min-w-0 break-words whitespace-pre-line text-ink">{value}</dd>
                </div>
            ))}
        </dl>
    );
};

const ConfirmAppointmentDialog = ({ appointment: a, onClose, onSubmit }) => {
    const [busy, submit] = useSubmit(onSubmit);
    const [before, middle, after] = TEXT.CONFIRM_BODY;
    return (
        <Modal title={TEXT.CONFIRM_TITLE} description={`${a.patientName} · ${phoneText(a.patientPhoneNumber)}`} onClose={onClose}>
            <form
                onSubmit={(event) => {
                    event.preventDefault();
                    submit();
                }}
            >
                <p className="text-body-sm text-body">
                    {before}
                    <b className="text-ink">
                        {longDate(a.appointmentDate)}, {slotOf(a)}
                    </b>
                    {middle}
                    {a.doctorName ?? TEXT.NO_DOCTOR}
                    {after}
                </p>
                <PatientDetails appointment={a} />
                <DialogActions onClose={onClose} closeLabel={TEXT.CLOSE} submitLabel={TEXT.CONFIRM} busy={busy} />
            </form>
        </Modal>
    );
};

export default ConfirmAppointmentDialog;
