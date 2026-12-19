import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

// "Chi phí điều trị" of the session: the cost planned in the treatment option (an estimate), and what the session costs
// from the procedures done (price x quantity), which the patient pays at the cashier once the session is done.
// estimated: the session's planned cost (null = not planned); actual: the sum of its procedures (null = none yet).
// examFee: on a visit booked for this session, { amount, charge } — the doctor ticks it when the patient was checked
// again (a long gap since the last visit); not ticked, the desk collects no exam fee. onExamFeeChange(charge).
const Row = ({ label, value, strong }) => (
    <p className="flex items-baseline justify-between gap-3 text-body-sm">
        <span className="text-body">{label}</span>
        <span className={`num ${strong ? "font-semibold text-ink" : "text-body"}`}>{value == null ? "—" : `${formatNumber(value)} ₫`}</span>
    </p>
);

const SessionInvoiceCard = ({ estimated = null, actual = null, examFee = null, examFeeBusy = false, onExamFeeChange }) => (
    <ClinicalExamSection title="Chi phí điều trị" bodyClassName="flex flex-col gap-2.5">
        <Row label="Chi phí dự kiến (phương án)" value={estimated} />
        <Row label="Chi phí theo thủ thuật" value={actual} strong />
        {examFee && (
            <label className="mt-1 flex min-h-11 cursor-pointer items-start gap-3 border-t border-border pt-3">
                <input
                    type="checkbox"
                    className="mt-0.5 size-4 shrink-0"
                    checked={examFee.charge}
                    disabled={examFeeBusy}
                    onChange={(event) => onExamFeeChange?.(event.target.checked)}
                />
                <span className="min-w-0 flex-1">
                    <span className="flex items-baseline justify-between gap-3 text-body-sm">
                        <span className="font-semibold text-ink">Thu phí khám</span>
                        <span className="num text-body">{formatNumber(examFee.amount)} ₫</span>
                    </span>
                    <span className="block text-caption text-muted">Tích khi đã khám lại bệnh nhân trước khi điều trị. Không tích thì lễ tân không thu phí khám.</span>
                </span>
            </label>
        )}
    </ClinicalExamSection>
);

export default SessionInvoiceCard;
