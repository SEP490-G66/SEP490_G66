import DashboardSection from "@/components/dashboard/DashboardSection";
import KeyValueList from "@/components/ui/KeyValueList";
import { formatDate, formatWeekday } from "@/utils/format";

const TITLE_ID = "visit-info-title";

// "Thông tin khám" of one visit (Figma: Chi tiết lần khám). Allergies are highlighted in red.
// visit: { date, doctorName, services: string[], history, conditions, allergies }
const VisitInfoCard = ({ visit }) => {
    const services = visit.services ?? [];
    const items = [
        { label: "Ngày khám", value: visit.date ? `${formatWeekday(visit.date)}, ${formatDate(visit.date)}` : "" },
        { label: "Tiểu sử bệnh", value: visit.history },
        { label: "Bác sĩ phụ trách", value: visit.doctorName },
        { label: "Bệnh nền", value: visit.conditions || "Không có" },
        { label: "Dị ứng", value: visit.allergies || "Không có", tone: visit.allergies ? "danger" : undefined },
        {
            label: "Dịch vụ",
            wide: true,
            // One service per item: its name, then its type ("Dịch vụ · Loại") on a smaller line under it
            value: services.length ? (
                <ul className="flex flex-col gap-2">
                    {services.map((name, index) => {
                        const [service, ...type] = name.split(" · ");
                        return (
                            <li key={`${name}-${index}`} className="flex gap-2">
                                <span className="mt-2 size-1.5 shrink-0 rounded-full bg-primary" aria-hidden="true" />
                                <span className="min-w-0">
                                    <span className="block">{service}</span>
                                    {type.length > 0 && <span className="block text-caption text-muted">{type.join(" · ")}</span>}
                                </span>
                            </li>
                        );
                    })}
                </ul>
            ) : null,
        },
    ];

    return (
        <DashboardSection id={TITLE_ID} title="Thông tin khám">
            <KeyValueList items={items} columns={2} />
        </DashboardSection>
    );
};

export default VisitInfoCard;
