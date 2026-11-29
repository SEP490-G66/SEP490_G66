import { useState } from "react";
import { CalendarClock, Info } from "lucide-react";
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
import { formatDate, formatTimeRange, formatWeekday, getClinicToday } from "@/utils/format";
import { BOOKING_MAX_DAYS_AHEAD, VALIDATION_MESSAGES } from "@/utils/messages";

const REASONS = ["Bận việc", "Bị ốm", "Đi xa", "Lý do khác"];
const OTHER = "Lý do khác";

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
// (otherwise any doctor, "Phòng khám sắp xếp")
const SlotPicker = ({ visit, today, slot, onSlot, error }) => {
    const [preferredDate] = useState(() => preferredDateOf(visit.date, today));
    const week = useRescheduleWeek(visit.services, { today, preferredDate, doctorId: visit.doctorId ? String(visit.doctorId) : "" });
    const { day } = week;
    const selected = slot && slot.date === day && week.slots?.some((item) => item.slotStart === slot.slotStart) ? slot : null;

    return (
        <>
            <section>
                <BookingSectionHeading number={1} title="Ngày muốn đổi sang" />
                <p className="mb-2 text-body-sm text-muted">{visit.doctorName ? `Lịch trống của ${visit.doctorName}` : "Phòng khám sắp xếp bác sĩ"}</p>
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
                <section className="mt-6">
                    <BookingSectionHeading number={2} title="Khung giờ muốn đổi sang" />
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

// "Đổi lịch" / "Huỷ lịch" on a visit the clinic arranged: sends a request to the front desk, the visit stays as it is
// until the desk acts. visit: { title, dateText, timeText, doctorName, sourceText, date, services, doctorId,
// appointmentId | treatmentPlanStageId }. type: CHANGE_REQUEST_TYPE.
const ChangeRequestModal = ({ visit, type, onSent, onClose }) => {
    const [today] = useState(getClinicToday);
    const [reason, setReason] = useState(REASONS[0]);
    const [otherReason, setOtherReason] = useState("");
    const [slot, setSlot] = useState(null);
    const [slotError, setSlotError] = useState(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);
    const reschedule = type === CHANGE_REQUEST_TYPE.RESCHEDULE;

    const send = async (event) => {
        event.preventDefault();
        if (reschedule && !slot) {
            setSlotError(VALIDATION_MESSAGES.SLOT_REQUIRED);
            focusFirstSlot();
            return;
        }
        const finalReason = reason === OTHER ? otherReason.trim() : reason;
        if (!finalReason) {
            setError("Nhập lý do của bạn.");
            return;
        }
        setBusy(true);
        const response = await sendChangeRequest({
            appointmentId: visit.appointmentId ?? null,
            treatmentPlanStageId: visit.appointmentId ? null : visit.treatmentPlanStageId,
            type,
            reason: finalReason,
            preferredTimes: reschedule ? [wishText(slot.date, slot.slotStart)] : [],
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
            <form noValidate onSubmit={send} className="mt-5 flex flex-col gap-5">
                <div className="grid gap-3 rounded-xl border border-border bg-surface-tint p-4 sm:grid-cols-[1fr_1fr]">
                    <div className="min-w-0">
                        <p className="text-label text-muted">Lịch hiện tại</p>
                        <p className="mt-1 font-semibold text-ink">{visit.title}</p>
                        <p className="num text-body-sm text-body">{[visit.dateText, visit.timeText].filter(Boolean).join(" · ")}</p>
                        <p className="text-caption text-muted">{[visit.doctorName, visit.sourceText].filter(Boolean).join(" · ")}</p>
                    </div>
                    {reschedule && (
                        <div className="min-w-0 rounded-lg bg-canvas p-3">
                            <p className="text-label text-primary">Muốn đổi sang</p>
                            <p className="num mt-1 text-body-sm text-ink">
                                {slot ? `${formatTimeRange(slot.slotStart, slot.slotEnd)}, ${formatWeekday(slot.date)} ${formatDate(slot.date)}` : "Chọn ngày và khung giờ bên dưới"}
                            </p>
                        </div>
                    )}
                </div>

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

                <fieldset className="field">
                    <legend className="label label-required">{reschedule ? "Lý do đổi lịch" : "Lý do huỷ"}</legend>
                    <div className="flex flex-wrap gap-2">
                        {REASONS.map((item) => (
                            <button
                                key={item}
                                type="button"
                                aria-pressed={reason === item}
                                onClick={() => {
                                    setReason(item);
                                    setError(null);
                                }}
                                className={cx(
                                    "min-h-9 rounded-full border px-4 text-body-sm transition-colors",
                                    reason === item ? "border-primary bg-primary text-on-primary" : "border-border bg-canvas text-ink hover:border-primary hover:text-primary",
                                )}
                            >
                                {item}
                            </button>
                        ))}
                    </div>
                    {reason === OTHER && (
                        <input
                            className="input mt-2"
                            maxLength={200}
                            placeholder="Nhập lý do của bạn"
                            aria-label="Lý do khác"
                            value={otherReason}
                            onChange={(event) => {
                                setOtherReason(event.target.value);
                                setError(null);
                            }}
                        />
                    )}
                </fieldset>

                <p className="flex gap-2 rounded-md bg-primary-softer px-3 py-2.5 text-body-sm text-ink">
                    <Info className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
                    <span>
                        Yêu cầu được gửi cho lễ tân. Lịch <strong>vẫn giữ nguyên</strong> cho đến khi lễ tân xác nhận.
                    </span>
                </p>

                {error && (
                    <p role="alert" className="error-text">
                        {error}
                    </p>
                )}

                <div className="modal-actions -mx-6 border-t border-border px-6 pt-4">
                    {reschedule && (
                        <p className="mr-auto hidden items-center gap-2 text-body-sm text-muted sm:flex">
                            <CalendarClock className="size-4" aria-hidden="true" />
                            Lễ tân sẽ liên hệ để xác nhận.
                        </p>
                    )}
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
