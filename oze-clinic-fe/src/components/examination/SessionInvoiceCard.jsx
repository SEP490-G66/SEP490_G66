import { cx } from "@/utils/cx";
import { proceduresTotal } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

const money = (amount) => `${formatNumber(amount)} ₫`;

const Row = ({ label, children }) => (
    <p className="flex items-baseline justify-between gap-3 text-body-sm">
        <span className="text-body">{label}</span>
        {children}
    </p>
);

// "Chi phí điều trị" of the session: the planned cost (from the treatment plan), the actual cost (the procedures' total)
// and the difference. Both are kept apart; what the patient pays and when is settled at the cashier.
// estimated: the session's planned cost (null = not planned); items: the procedures done.
const SessionInvoiceCard = ({ estimated = null, items = [] }) => {
    const actual = proceduresTotal(items);
    const difference = estimated == null ? null : actual - estimated;

    return (
        <ClinicalExamSection title="Chi phí điều trị" bodyClassName="flex flex-col gap-2.5">
            <Row label="Chi phí dự kiến">
                <span className="num font-medium text-ink">{estimated == null ? "—" : money(estimated)}</span>
            </Row>
            <Row label="Chi phí thực tế">
                <span className="num font-semibold text-ink">{money(actual)}</span>
            </Row>
            <div className="border-t border-border pt-2.5">
                <Row label="Chênh lệch">
                    <span
                        className={cx(
                            "num font-semibold",
                            difference == null || difference === 0 ? "text-ink" : difference > 0 ? "text-danger" : "text-success",
                        )}
                    >
                        {difference == null ? "—" : `${difference > 0 ? "+" : difference < 0 ? "−" : ""}${money(Math.abs(difference))}`}
                    </span>
                </Row>
            </div>
        </ClinicalExamSection>
    );
};

export default SessionInvoiceCard;
