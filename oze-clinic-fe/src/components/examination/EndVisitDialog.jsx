import { useId, useRef, useState } from "react";
import Modal from "@/components/ui/Modal";
import { addDaysToDate, dayText, slotRange } from "@/utils/booking";
import { cx } from "@/utils/cx";
import { EXAM_FOLLOW_UP_TEXT as FU } from "@/utils/messages";

const Count = ({ label, value }) => (
    <div className="flex flex-1 flex-col gap-0.5 rounded-lg bg-surface-tint px-3.5 py-2.5">
        <dt className="text-caption text-muted">{label}</dt>
        <dd className="num font-semibold text-ink">{value}</dd>
    </div>
);

// The last step of the visit: "Có cần tái khám không?". The doctor only picks the day; the front desk is notified
// and books the time. A follow-up appointment already booked is shown read only.
const FollowUpChoice = ({ booked, need, setNeed, date, setDate, today }) => {
    const ids = { yes: useId(), no: useId(), date: useId() };
    if (booked) {
        const [label, tone] = FU.STATES[booked.status] ?? [booked.status, "badge-neutral"];
        return (
            <div className="rounded-lg border border-border px-4 py-3 text-body-sm">
                <p className="font-semibold text-ink">{FU.TITLE}</p>
                <p className="mt-1 flex flex-wrap items-center gap-2 text-body">
                    <span className="num">{dayText(booked.date, true)} · {slotRange(booked.slotStart, booked.slotEnd)}</span>
                    <span className={cx("badge", tone)}>{label}</span>
                </p>
            </div>
        );
    }
    return (
        <fieldset className="rounded-lg border border-border px-4 py-3">
            <legend className="px-1 text-body-sm font-semibold text-ink">{FU.QUESTION}</legend>
            <div className="flex flex-wrap gap-x-6 gap-y-2 pt-1">
                <label htmlFor={ids.no} className="flex items-center gap-2 text-body-sm">
                    <input id={ids.no} type="radio" name="end-visit-follow-up" checked={!need} onChange={() => setNeed(false)} />
                    {FU.NO}
                </label>
                <label htmlFor={ids.yes} className="flex items-center gap-2 text-body-sm">
                    <input id={ids.yes} type="radio" name="end-visit-follow-up" checked={need} onChange={() => setNeed(true)} />
                    {FU.YES}
                </label>
            </div>
            {need && (
                <div className="field mt-3">
                    <label htmlFor={ids.date} className="label label-required">
                        {FU.DATE}
                    </label>
                    <input id={ids.date} type="date" className="input max-w-56" min={addDaysToDate(today, 1)} value={date} onChange={(e) => setDate(e.target.value)} />
                </div>
            )}
        </fieldset>
    );
};

// A patient in an agreed treatment plan comes back for its next session (already dated), so no follow-up is asked
const NextPlanSession = ({ session }) => (
    <div className="rounded-lg border border-border px-4 py-3 text-body-sm">
        <p className="font-semibold text-ink">Buổi tiếp theo</p>
        <p className="num mt-1 text-body">{[session.service, session.title, session.date && dayText(session.date, true)].filter(Boolean).join(" · ")}</p>
    </div>
);

// "Kết thúc lượt khám": what the visit recorded, then "Có cần tái khám không?" (or the plan's next session), then where the patient goes. A prescription
// with medicines is finalized on confirm. summary: { diagnoses, treatments, medicines }; followUp: { date } already
// picked or null; booked: the follow-up appointment already booked or null; today: yyyy-mm-dd.
// onConfirm(followUpDate): yyyy-mm-dd, or null for no follow-up (undefined when the appointment is already booked).
const EndVisitDialog = ({ patientName, queueNumber, summary, followUp = null, booked = null, nextSession = null, today, busy = false, onConfirm, onClose }) => {
    const cancelRef = useRef(null);
    const inPlan = !booked && Boolean(nextSession);
    const [need, setNeed] = useState(!inPlan && Boolean(followUp?.date));
    const [date, setDate] = useState(followUp?.date ?? "");
    const [tried, setTried] = useState(false);
    const missingDate = !booked && need && !date;
    const pastDate = !booked && need && date && date <= today;

    const confirm = () => {
        setTried(true);
        if (missingDate || pastDate) return;
        onConfirm(booked ? undefined : need && !inPlan ? date : null);
    };

    return (
        <Modal title="Kết thúc lượt khám" description={`${patientName} · Số ${queueNumber}`} onClose={onClose} closeDisabled={busy} initialFocusRef={cancelRef}>
            <dl className="mt-5 flex flex-wrap gap-2.5">
                <Count label="Chẩn đoán" value={summary.diagnoses} />
                <Count label="Điều trị" value={summary.treatments} />
                <Count label="Đơn thuốc" value={summary.medicines ? `${summary.medicines} thuốc` : "Không"} />
            </dl>
            <div className="mt-4">
                {inPlan ? (
                    <NextPlanSession session={nextSession} />
                ) : (
                    <FollowUpChoice booked={booked} need={need} setNeed={setNeed} date={date} setDate={setDate} today={today} />
                )}
                {tried && (missingDate || pastDate) && (
                    <p role="alert" className="mt-2 text-caption text-danger">
                        {missingDate ? FU.ERR_DATE : FU.ERR_FUTURE}
                    </p>
                )}
            </div>
            <p className="mt-4 text-body-sm text-body">
                Bệnh nhân ra quầy lễ tân thanh toán.
                {summary.medicines > 0 && " Đơn thuốc sẽ được chốt và không sửa được nữa."}
            </p>
            <div className="modal-actions -mx-6 mt-5 border-t border-border px-6 pt-4">
                <button ref={cancelRef} type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                    Quay lại
                </button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={confirm}>
                    {busy && <span className="btn-spinner" aria-hidden="true" />}
                    Kết thúc lượt khám
                </button>
            </div>
        </Modal>
    );
};

export default EndVisitDialog;
