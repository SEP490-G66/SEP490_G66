import { planSummary } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

const money = (amount) => `${formatNumber(amount)} ₫`;

const Count = ({ label, value }) => (
    <p className="flex items-baseline justify-between gap-3 text-body-sm">
        <span className="text-body">{label}</span>
        <span className="num font-semibold text-ink">{value}</span>
    </p>
);

// "Tóm tắt phương án": the number of services and sessions, each service in treatment order with its cost and number of
// sessions, then the estimated total (each cost counted once). titleOf(service) -> the name shown for it (its type's name).
const PlanSummaryCard = ({ services = [], titleOf = (service) => service.name }) => {
    const summary = planSummary(services);

    return (
        <ClinicalExamSection title="Tóm tắt phương án" bodyClassName="flex flex-col gap-4">
            <div className="flex flex-col gap-1.5">
                <Count label="Số dịch vụ" value={services.length} />
                <Count label="Số buổi đã lập" value={summary.sessions} />
            </div>
            {services.length > 0 && (
                <ol className="flex flex-col gap-3 border-t border-border pt-4">
                    {services.map((service, index) => (
                        <li key={service.id} className="flex flex-col gap-0.5">
                            <p className="flex items-baseline justify-between gap-3">
                                <span className="min-w-0 font-semibold text-ink">
                                    {index + 1}. {titleOf(service)}
                                </span>
                                <span className="num shrink-0 font-semibold text-ink text-[18px]">{money(summary.perService[index].cost)}</span>
                            </p>
                            <p className="num text-caption text-muted">{service.sessions.length} buổi điều trị</p>
                        </li>
                    ))}
                </ol>
            )}

            <div className="flex items-baseline justify-between gap-3 border-t border-border pt-4">
                <span className="font-semibold text-ink">Tổng chi phí dự kiến</span>
                <span className="num font-heading text-heading-3 text-primary">{money(summary.total)}</span>
            </div>
        </ClinicalExamSection>
    );
};

export default PlanSummaryCard;
