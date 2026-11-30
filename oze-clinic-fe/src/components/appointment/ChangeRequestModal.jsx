import { useState } from "react";
import { toast } from "react-toastify";
import BookingDayStrip from "@/components/booking/BookingDayStrip";
import { BookingSectionHeading } from "@/components/booking/BookingSchedule";
import BookingSlotGrid from "@/components/booking/BookingSlotGrid";
import BookingWeekPicker from "@/components/booking/BookingWeekPicker";
import Modal from "@/components/ui/Modal";
import useRescheduleWeek from "@/hooks/useRescheduleWeek";
import { CHANGE_REQUEST_TYPE, sendChangeRequest } from "@/services/appointmentChangeRequestService";
import { BOOKING_IDS, addDaysToDate } from "@/utils/booking";
import { cx } from "@/utils/cx";
import { getClinicToday } from "@/utils/format";
import { BOOKING_MAX_DAYS_AHEAD, VALIDATION_MESSAGES } from "@/utils/messages";

const REASON_ID = "change-request-reason";
const REASON_ERROR_ID = "change-request-reason-error";

// Cancelling a treatment session: just this date, or the patient does not want the session any more (the doctor
// in charge then reviews the plan)
const CANCEL_WISHES = [
    { stop: false, label: "Chỉ huỷ lần hẹn này", hint: "Vẫn tiếp tục điều trị, xếp lịch khác sau." },
    { stop: true, label: "Không muốn làm buổi điều trị này nữa", hint: "Phòng khám sẽ báo bác sĩ tư vấn." },
];

// The day after the visit, kept inside the bookable window
const preferredDateOf = (date, today) => {
    const max = addDaysToDate(today, BOOKING_MAX_DAYS_AHEAD);
    const next = date ? addDaysToDate(date, 1) : today;
    if (next < today) return today;
    return next > max ? max : next;
};

// "2026-12-07" + "09:30:00" -> "07/12 · 09:30" (the request's preferred time, as the front desk reads it)
const wishText = (date, slotStart) => `${date.slice(8, 10)}/${date.slice(5, 7)} · ${String(slotStart).slice(0, 5)}`;

const focusFirstSlot = () => (document.getElementById(BOOKING_IDS.SLOTS)?.querySelector("input:not([disabled])") ?? document.getElementById(BOOKING_IDS.WEEK_BUTTON))?.focus();

// The new day and slot, picked the way the booking page does: the visit's services, with its doctor when it has one
// (otherwise any doctor)
const SlotPicker = ({ visit, today, slot, onSlot, error }) => {
    const [preferredDate] = useState(() => preferredDateOf(visit.date, today));
    const week = useRescheduleWeek(visit.services, { today, preferredDate, doctorId: visit.doctorId ? String(visit.doctorId) : "" });
    const { day } = week;
    const selected = slot && slot.date === day && week.slots?.some((item) => item.slotStart === slot.slotStart) ? slot : null;

    return (
        <>
            <section>
                <BookingSectionHeading number={1} title="Chọn ngày" />
                <BookingWeekPicker
                    weekStart={week.weekStart}
                    bounds={week.bounds}
                    today={today}
                    calendar={week.calendar}
                    label="Ngày muốn đổi sang"
                    onToggle={week.actions.toggleCalendar}
                    onMonth={week.actions.changeMonth}
                    onWeek={week.actions.pickWeek}
                    onClose={week.actions.closeCalendar}
                    onPrev={week.actions.prevWeek}
                    onThisWeek={week.actions.thisWeek}
                    onNext={week.actions.nextWeek}
                />
                {week.servicesError ? (
                    <p role="alert" className="alert alert-warning mt-3 block">
                        {week.servicesError}
                    </p>
                ) : (
                    <BookingDayStrip
                        weekStart={week.weekStart}
                        today={today}
                        days={week.days}
                        busy={week.rangeBusy}
                        error={week.rangeError}
                        selected={day}
                        info={null}
                        onSelect={(date) => {
                            week.actions.selectDay(date);
                            onSlot(null);
                        }}
                        onRetry={week.actions.retryDays}
                    />
                )}
            </section>
            {day && (
                <section>
                    <BookingSectionHeading number={2} title="Chọn khung giờ" />
                    <BookingSlotGrid
                        slots={week.slots}
                        busy={week.slotsBusy}
                        error={week.slotsError}
                        selected={selected?.slotStart ?? null}
                        warning={null}
                        warningLive={false}
                        slotError={error}
                        legend="Khung giờ muốn đổi sang"
                        onSelect={(slotStart) => {
                            const item = week.slots?.find((entry) => entry.slotStart === slotStart);
                            if (item) onSlot({ date: day, slotStart: item.slotStart, slotEnd: item.slotEnd });
                        }}
                        onRetry={week.actions.reloadSlots}
                    />
                </section>
            )}
        </>
    );
};

// "Đổi lịch" / "Huỷ lịch" on a visit the clinic arranged: sends a request to the front desk.
// visit: { date, services, doctorId, appointmentId | treatmentPlanStageId }. type: CHANGE_REQUEST_TYPE.
const ChangeRequestModal = ({ visit, type, onSent, onClose }) => {
    const [today] = useState(getClinicToday);
    const [reason, setReason] = useState("");
    const [slot, setSlot] = useState(null);
    const [slotError, setSlotError] = useState(null);
    const [reasonError, setReasonError] = useState(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);
    const [stopTreatment, setStopTreatment] = useState(false);
    const reschedule = type === CHANGE_REQUEST_TYPE.RESCHEDULE;
    const askWish = !reschedule && Boolean(visit.isSession);

    const send = async (event) => {
        event.preventDefault();
        if (reschedule && !slot) {
            setSlotError(VALIDATION_MESSAGES.SLOT_REQUIRED);
            focusFirstSlot();
            return;
        }
        if (!reason.trim()) {
            setReasonError("Nhập lý do của bạn.");
            document.getElementById(REASON_ID)?.focus();
            return;
        }
        setBusy(true);
        const response = await sendChangeRequest({
            appointmentId: visit.appointmentId ?? null,
            treatmentPlanStageId: visit.appointmentId ? null : visit.treatmentPlanStageId,
            type,
            reason: reason.trim(),
            preferredTimes: reschedule ? [wishText(slot.date, slot.slotStart)] : [],
            stopTreatment: askWish && stopTreatment,
        });
        setBusy(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        toast.success(response.message);
        onSent();
    };

    return (
        <Modal title={reschedule ? "Đổi lịch hẹn" : "Huỷ lịch hẹn"} size={reschedule ? "xl" : undefined} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={send} className="mt-5 flex flex-col gap-6">
                {reschedule && (
                    <SlotPicker
                        visit={visit}
                        today={today}
                        slot={slot}
                        error={slotError}
                        onSlot={(next) => {
                            setSlot(next);
                            setSlotError(null);
                        }}
                    />
                )}

                {askWish && (
                    <fieldset className="field">
                        <legend className="label label-required">Bạn muốn</legend>
                        <div className="flex flex-col gap-2">
                            {CANCEL_WISHES.map((wish) => (
                                <label
                                    key={wish.label}
                                    className={cx(
                                        "flex cursor-pointer gap-3 rounded-lg border px-3 py-2.5",
                                        stopTreatment === wish.stop ? "border-primary bg-primary-softer" : "border-border",
                                    )}
                                >
                                    <input type="radio" name="cancel-wish" className="mt-1" checked={stopTreatment === wish.stop} onChange={() => setStopTreatment(wish.stop)} />
                                    <span>
                                        <span className="block font-semibold text-ink">{wish.label}</span>
                                        <span className="block text-body-sm text-muted">{wish.hint}</span>
                                    </span>
                                </label>
                            ))}
                        </div>
                    </fieldset>
                )}

                <div className="field">
                    {reschedule ? (
                        <BookingSectionHeading number={3} title="Lý do" />
                    ) : (
                        <label htmlFor={REASON_ID} className="label label-required">
                            Lý do
                        </label>
                    )}
                    <textarea
                        id={REASON_ID}
                        rows={3}
                        maxLength={200}
                        className="input h-auto min-h-20 py-2"
                        aria-label={reschedule ? "Lý do" : undefined}
                        aria-required="true"
                        aria-invalid={Boolean(reasonError)}
                        aria-describedby={reasonError ? REASON_ERROR_ID : undefined}
                        value={reason}
                        onChange={(event) => {
                            setReason(event.target.value);
                            setReasonError(null);
                            setError(null);
                        }}
                    />
                    {reasonError && (
                        <p id={REASON_ERROR_ID} className="error-text">
                            {reasonError}
                        </p>
                    )}
                </div>

                {error && (
                    <p role="alert" className="error-text">
                        {error}
                    </p>
                )}

                <div className="modal-actions">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Đóng
                    </button>
                    <button type="submit" className={cx("btn", reschedule ? "btn-primary" : "btn-danger")} disabled={busy}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        {reschedule ? "Gửi yêu cầu đổi lịch" : "Gửi yêu cầu huỷ"}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default ChangeRequestModal;
