import { formatNumber } from "@/utils/format";

// "Thu phí khám" of a visit booked for a plan session: the doctor ticks it when the patient was checked again before the
// treatment (a long gap since the last visit); not ticked, the desk collects no exam fee. Not ticked by default.
// examFee: { amount, charge }; busy while it is saved; onChange(charge).
const SessionExamFeeOption = ({ examFee, busy = false, onChange }) => (
    <label className="card-app flex min-h-11 cursor-pointer items-start gap-3 px-5 py-4">
        <input
            type="checkbox"
            className="mt-0.5 size-4 shrink-0"
            checked={examFee.charge}
            disabled={busy}
            onChange={(event) => onChange?.(event.target.checked)}
        />
        <span className="min-w-0 flex-1">
            <span className="flex items-baseline justify-between gap-3 text-body-sm">
                <span className="font-semibold text-ink">Thu phí khám</span>
                <span className="num text-body">{formatNumber(examFee.amount)} ₫</span>
            </span>
            <span className="block text-caption text-muted">Tích khi đã khám lại bệnh nhân trước khi điều trị. Không tích thì lễ tân không thu phí khám.</span>
        </span>
    </label>
);

export default SessionExamFeeOption;
