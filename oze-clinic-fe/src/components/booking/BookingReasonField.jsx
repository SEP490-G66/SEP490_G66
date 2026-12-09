import { BOOKING_IDS } from "@/utils/booking";
import { BOOKING_NOTE_MAX_LENGTH, BOOKING_TEXT } from "@/utils/messages";

const COUNT_ID = "booking-note-count";
const ERROR_ID = "booking-note-error";

// "Lý do khám": required on an online booking, the last field before the submit button
const BookingReasonField = ({ value, error, onChange }) => (
    <div className="field mt-7">
        <label htmlFor={BOOKING_IDS.NOTE} className="label label-required">
            {BOOKING_TEXT.REASON}
        </label>
        <textarea
            id={BOOKING_IDS.NOTE}
            className="input placeholder:text-muted"
            rows={3}
            required
            value={value}
            maxLength={BOOKING_NOTE_MAX_LENGTH}
            placeholder={BOOKING_TEXT.REASON_PLACEHOLDER}
            aria-invalid={Boolean(error) || undefined}
            aria-describedby={error ? `${ERROR_ID} ${COUNT_ID}` : COUNT_ID}
            onChange={(event) => onChange(event.target.value)}
        />
        <div className="flex items-start justify-between gap-3">
            {error && (
                <p id={ERROR_ID} className="error-text">
                    {error}
                </p>
            )}
            <p id={COUNT_ID} className="ml-auto text-caption text-muted">
                {value.length}/{BOOKING_NOTE_MAX_LENGTH}
            </p>
        </div>
    </div>
);

export default BookingReasonField;
