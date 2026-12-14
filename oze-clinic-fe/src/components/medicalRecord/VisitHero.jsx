import { ChevronLeft } from "lucide-react";
import { Link } from "react-router-dom";
import Breadcrumb from "@/components/navigation/Breadcrumb";

// Head of "Chi tiết lần khám": back link and breadcrumb, then a blue card with the visit code, the date and who/when.
// back: { to, label }; visit: { code, date, wd, doctor, time, actual: { start, end } }
// "Giờ khám thực tế" is when the doctor started and finished the exam, "—" while one of them is not recorded
const VisitHero = ({ back, visit }) => {
    const title = `Lần khám ${visit.date}`;
    const actual = visit.actual?.start && visit.actual?.end ? `${visit.actual.start} – ${visit.actual.end}` : "—";
    const meta = [
        { label: "Bác sĩ phụ trách", value: visit.doctor },
        { label: "Giờ hẹn", value: visit.time },
        { label: "Giờ khám thực tế", value: actual },
    ].filter((item) => item.value);

    return (
        <div className="mb-6 flex flex-col gap-3">
            <div className="flex items-center gap-3">
                <Link to={back.to} className="btn btn-secondary btn-icon size-8 max-md:size-11" aria-label={`Quay lại ${back.label}`} title={`Quay lại ${back.label}`}>
                    <ChevronLeft className="size-4" aria-hidden="true" />
                </Link>
                <Breadcrumb items={[{ label: back.label, href: back.to }, { label: title }]} />
            </div>
            <section className="rounded-2xl bg-linear-to-r from-primary-active to-primary p-6 text-white max-md:p-5">
                {visit.code && <p className="num text-caption text-white/80">{visit.code}</p>}
                <h1 className="mt-1 text-2xl font-bold text-white">{title}</h1>
                {visit.wd && <p className="text-white/80">{visit.wd}</p>}
                {meta.length > 0 && (
                    <dl className="mt-5 flex flex-wrap gap-x-10 gap-y-3 border-t border-white/25 pt-4">
                        {meta.map((item) => (
                            <div key={item.label}>
                                <dt className="text-caption text-white/80">{item.label}</dt>
                                <dd className="num mt-1 font-semibold">{item.value}</dd>
                            </div>
                        ))}
                    </dl>
                )}
            </section>
        </div>
    );
};

export default VisitHero;
