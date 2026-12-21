import { useEffect, useRef, useState } from "react";
import Modal from "@/components/ui/Modal";
import CompactSlotPicker from "@/components/booking/CompactSlotPicker";
import { DialogActions } from "./shared";
import { phoneText } from "./receptionUtils";
import { createReceptionBooking } from "@/services/bookingService";
import { clinicToday, getDoctorOptions } from "@/services/receptionService";
import { SCHEDULE_TEXT } from "@/utils/messages";
import { dmy } from "@/utils/calendar";

// Booking a plan session's time: the patient, session and service are those of the plan, so the front desk only picks a
// free time (from the real shifts, today on) and confirms. The doctor is the plan's; on a day that doctor has no free
// time (no shift, on leave, fully booked) another doctor may take the session, as the backend also allows.
// session: a getPendingPlanSessions row.
const PlanSessionBookDialog = ({ session, onClose, onBooked }) => {
    const today = clinicToday();
    const [slot, setSlot] = useState(null);
    const [slotError, setSlotError] = useState(null);
    const [alert, setAlert] = useState(null);
    const [busy, setBusy] = useState(false);
    const [pickerKey, setPickerKey] = useState(0);
    const [doctorId, setDoctorId] = useState(String(session.doctorId));
    const [doctors, setDoctors] = useState([]);
    const otherDoctor = doctorId !== String(session.doctorId);
    useEffect(() => {
        const controller = new AbortController();
        getDoctorOptions({ skipErrorPage: true, signal: controller.signal }).then((response) => {
            if (!response.success || controller.signal.aborted) return;
            const items = Array.isArray(response.data) ? response.data : (response.data?.items ?? []);
            setDoctors(items.filter((d) => d.id !== session.doctorId).map((d) => ({ id: d.id, name: d.fullName })));
        });
        return () => controller.abort();
    }, [session.doctorId]);
    // The same booking sent twice (double click, retry) is saved once
    const attempt = useRef(crypto.randomUUID());
    const serviceIds = session.serviceId ? [session.serviceId] : [];
    const variantIds = session.serviceVariantId ? [session.serviceVariantId] : [];
    // Another doctor: only on the days the plan's doctor has no time left
    const lookup = { serviceIds, variantIds, treatmentPlanStageId: session.stageId, onlyIfNotFree: otherDoctor ? session.doctorId : null };

    const submit = async () => {
        if (!slot) {
            setSlotError("Chọn một giờ trống.");
            return;
        }
        setBusy(true);
        setAlert(null);
        const result = await createReceptionBooking({
            PatientId: session.patientId,
            TreatmentPlanStageId: session.stageId,
            ServiceId: serviceIds,
            VariantId: variantIds,
            Date: slot.date,
            SlotStart: slot.slotStart,
            DoctorId: Number(doctorId),
            idempotencyKey: attempt.current,
        });
        setBusy(false);
        if (result.success) {
            onBooked(result.data);
            return;
        }
        // Taken meanwhile or no longer bookable: pick again from fresh times
        attempt.current = crypto.randomUUID();
        setSlot(null);
        setPickerKey((n) => n + 1);
        setAlert(result.submitError ?? result.message ?? "Không đặt được giờ này. Chọn giờ khác.");
    };

    return (
        <Modal title="Xếp lịch buổi điều trị" size="lg" onClose={onClose} closeDisabled={busy}>
            <form
                noValidate
                className="mt-5 space-y-4"
                onSubmit={(event) => {
                    event.preventDefault();
                    if (!busy) submit();
                }}
            >
                <div className="rounded-md border border-border bg-canvas px-3.5 py-2.5">
                    <p className="text-body-sm font-semibold text-ink">
                        {session.patientName} · <span className="num">{session.patientCode}</span>
                        {session.patientPhoneNumber && (
                            <>
                                {" "}
                                · <span className="num">{phoneText(session.patientPhoneNumber)}</span>
                            </>
                        )}
                    </p>
                    <p className="mt-0.5 text-body-sm text-body">
                        {[
                            SCHEDULE_TEXT.SESSION_OF(session.stageNumber, session.totalStages),
                            session.serviceName || session.stageName,
                            session.doctorName,
                            session.scheduledDate && SCHEDULE_TEXT.PENDING_DUE(dmy(session.scheduledDate)),
                        ]
                            .filter(Boolean)
                            .join(" · ")}
                    </p>
                </div>
                <div className="field">
                    <label className="label" htmlFor="plan-book-doctor">
                        Bác sĩ
                    </label>
                    <select
                        id="plan-book-doctor"
                        className="input"
                        value={doctorId}
                        onChange={(event) => {
                            setDoctorId(event.target.value);
                            setSlot(null);
                            setSlotError(null);
                            setAlert(null);
                        }}
                    >
                        <option value={String(session.doctorId)}>{session.doctorName} (bác sĩ thực hiện)</option>
                        {doctors.map((d) => (
                            <option key={d.id} value={String(d.id)}>
                                {d.name}
                            </option>
                        ))}
                    </select>
                    {otherDoctor && (
                        <p className="mt-1 text-body-sm text-warning">Chỉ đặt được ngày {session.doctorName} (bác sĩ chính) không còn giờ trống. Báo bệnh nhân đổi bác sĩ.</p>
                    )}
                </div>
                <CompactSlotPicker
                    key={`${doctorId}|${pickerKey}`}
                    today={today}
                    minDate={today}
                    doctorId={Number(doctorId)}
                    initialDate={session.scheduledDate}
                    showEarliest
                    lookup={lookup}
                    value={slot}
                    slotError={slotError}
                    onChange={(next) => {
                        setSlot(next);
                        if (next) setSlotError(null);
                    }}
                />
                {alert && (
                    <p role="alert" className="alert alert-danger">
                        {alert}
                    </p>
                )}
                <DialogActions onClose={onClose} submitLabel="Xác nhận" busy={busy} closeDisabled={busy} closeLabel="Quay lại" />
            </form>
        </Modal>
    );
};

export default PlanSessionBookDialog;
