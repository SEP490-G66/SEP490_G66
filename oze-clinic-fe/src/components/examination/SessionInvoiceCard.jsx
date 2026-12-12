import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

// "Chi phí điều trị" of the session: the cost planned in the treatment option (an estimate), and what the session costs
// from the procedures done (price x quantity), which the patient pays at the cashier once the session is done.
// estimated: the session's planned cost (null = not planned); actual: the sum of its procedures (null = none yet).
const Row = ({ label, value, strong }) => (
    <p className="flex items-baseline justify-between gap-3 text-body-sm">
        <span className="text-body">{label}</span>
        <span className={`num ${strong ? "font-semibold text-ink" : "text-body"}`}>{value == null ? "—" : `${formatNumber(value)} ₫`}</span>
    </p>
);

const SessionInvoiceCard = ({ estimated = null, actual = null }) => (
    <ClinicalExamSection title="Chi phí điều trị" bodyClassName="flex flex-col gap-2.5">
        <Row label="Chi phí dự kiến (phương án)" value={estimated} />
        <Row label="Chi phí theo thủ thuật" value={actual} strong />
    </ClinicalExamSection>
);

export default SessionInvoiceCard;
