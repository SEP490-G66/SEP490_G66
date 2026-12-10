import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

// "Chi phí điều trị" of the session: what its service costs in the plan the patient agreed to. The procedures carry no
// price; what the patient pays and when is settled at the cashier. estimated: the session's planned cost (null = not planned).
const SessionInvoiceCard = ({ estimated = null }) => (
    <ClinicalExamSection title="Chi phí điều trị" bodyClassName="flex flex-col gap-2.5">
        <p className="flex items-baseline justify-between gap-3 text-body-sm">
            <span className="text-body">Chi phí buổi điều trị</span>
            <span className="num font-semibold text-ink">{estimated == null ? "—" : `${formatNumber(estimated)} ₫`}</span>
        </p>
    </ClinicalExamSection>
);

export default SessionInvoiceCard;
