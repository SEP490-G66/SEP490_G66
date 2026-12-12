import { useEffect, useId, useRef, useState } from "react";
import ImagingPanel from "@/components/medicalRecord/ImagingPanel";
import RecordStatusBadge from "@/components/medicalRecord/RecordStatusBadge";
import Modal from "@/components/ui/Modal";
import { getVisitDetail } from "@/services/examinationService";
import { displayText } from "@/utils/medicalRecord";
import { MEDICAL_RECORD_PLAN_STATUS } from "@/utils/messages";
import AddendumList from "./AddendumList";

const Section = ({ title, children }) => {
    const titleId = useId();
    return (
        <section aria-labelledby={titleId} className="flex flex-col gap-2">
            <h3 id={titleId} className="font-semibold text-ink">
                {title}
            </h3>
            {children}
        </section>
    );
};

const EmptyNote = ({ children }) => <p className="rounded-md bg-surface-tint px-3 py-2.5 text-muted">{children}</p>;

const TableBox = ({ children }) => <div className="overflow-x-auto rounded-lg border border-border">{children}</div>;

const PlanRow = ({ plan }) => {
    const percent = plan.total ? Math.round((plan.done / plan.total) * 100) : 0;
    const meta = [plan.code && `Mã ${plan.code}`, plan.start && `Lập ${plan.start}`].filter(Boolean).join(" · ");

    return (
        <div className="flex flex-col gap-2 rounded-lg border border-border p-4">
            <div className="flex flex-wrap items-center gap-2">
                <p className="font-semibold text-ink">{displayText(plan.name || null)}</p>
                <RecordStatusBadge status={plan.status} labels={MEDICAL_RECORD_PLAN_STATUS} />
            </div>
            {meta && <p className="text-caption text-muted">{meta}</p>}
            <div className="flex items-center gap-3">
                <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-border" aria-hidden="true">
                    <span className="block h-full rounded-full bg-success-solid" style={{ width: `${percent}%` }} />
                </span>
                <span className="num shrink-0 text-caption font-medium text-body">
                    Tiến độ: đã xong {plan.done}/{plan.total} buổi
                </span>
            </div>
        </div>
    );
};

const SessionRow = ({ session }) => (
    <div className="flex flex-col gap-2 rounded-lg border border-border p-4">
        <div className="flex flex-wrap items-center gap-2">
            <p className="font-semibold text-ink">{session.title}</p>
            {session.inProgress && <span className="badge badge-info">Đang thực hiện</span>}
        </div>
        {session.plan && <p className="-mt-1 text-caption text-muted">{session.plan}</p>}
        {session.procedures.length > 0 ? (
            <ul className="flex list-disc flex-col gap-1 pl-5">
                {session.procedures.map((item, index) => (
                    <li key={`${index}-${item}`}>{item}</li>
                ))}
            </ul>
        ) : (
            <p className="text-caption text-muted">Chưa ghi thủ thuật.</p>
        )}
        {session.result && (
            <p className="text-caption text-body">
                <b className="font-semibold">Kết quả:</b> {session.result}
            </p>
        )}
        {session.note && (
            <p className="text-caption text-body">
                <b className="font-semibold">Ghi chú:</b> {session.note}
            </p>
        )}
    </div>
);

const DetailBody = ({ detail }) => (
    <div className="mt-5 flex flex-col gap-5">
        <dl className="grid grid-cols-1 gap-x-6 gap-y-3 rounded-lg bg-surface-tint px-4 py-3 sm:grid-cols-2">
            {[
                ["Bác sĩ", detail.doctor],
                ["Dịch vụ", detail.service],
                ["Lý do khám", detail.reason],
                ["Hẹn tái khám", detail.nextVisit],
            ].map(([label, value]) => (
                <div key={label} className="min-w-0">
                    <dt className="text-caption text-muted">{label}</dt>
                    <dd className="font-medium text-ink">{displayText(value || null)}</dd>
                </div>
            ))}
        </dl>

        {detail.notes && (
            <Section title="Triệu chứng và ghi chú khám">
                <p className="whitespace-pre-line">{detail.notes}</p>
            </Section>
        )}

        <Section title="Chẩn đoán">
            {detail.diagnoses.length ? (
                <TableBox>
                    <table className="table">
                        <thead>
                            <tr>
                                <th scope="col">Mã ICD</th>
                                <th scope="col">Chẩn đoán</th>
                                <th scope="col">Răng</th>
                            </tr>
                        </thead>
                        <tbody>
                            {detail.diagnoses.map((item, index) => (
                                <tr key={item.id ?? `${index}-${item.code}`}>
                                    <td className="num font-semibold text-ink">{displayText(item.code || null)}</td>
                                    <td className="min-w-44">{item.name}</td>
                                    <td className="num whitespace-nowrap">{displayText(item.teeth || null)}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </TableBox>
            ) : (
                <EmptyNote>Buổi này chưa ghi chẩn đoán.</EmptyNote>
            )}
        </Section>

        <Section title="Thủ thuật đã thực hiện">
            {detail.sessions.length ? (
                detail.sessions.map((session) => <SessionRow key={session.id} session={session} />)
            ) : (
                <EmptyNote>Buổi này không thực hiện buổi điều trị nào.</EmptyNote>
            )}
        </Section>

        <Section title="Kế hoạch điều trị">
            {detail.plans.length ? detail.plans.map((plan) => <PlanRow key={plan.id} plan={plan} />) : <EmptyNote>Buổi này không lập kế hoạch điều trị.</EmptyNote>}
        </Section>

        <Section title="Đơn thuốc">
            {detail.prescription?.items.length ? (
                <>
                    <TableBox>
                        <table className="table">
                            <thead>
                                <tr>
                                    <th scope="col">Thuốc</th>
                                    <th scope="col">Số lượng</th>
                                    <th scope="col">Cách dùng</th>
                                </tr>
                            </thead>
                            <tbody>
                                {detail.prescription.items.map((item) => (
                                    <tr key={item.id}>
                                        <td className="min-w-40">
                                            <b className="font-semibold text-ink">{item.name}</b>
                                            {item.strength && <p className="text-caption text-muted">{item.strength}</p>}
                                        </td>
                                        <td className="whitespace-nowrap">{item.quantity}</td>
                                        <td className="min-w-56">{displayText(item.usage || null)}</td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </TableBox>
                    {detail.prescription.note && (
                        <p className="text-caption text-body">
                            <b className="font-semibold">Lời dặn:</b> {detail.prescription.note}
                        </p>
                    )}
                </>
            ) : (
                <EmptyNote>Buổi này không kê đơn thuốc.</EmptyNote>
            )}
        </Section>

        <Section title="Phim chụp X-quang">
            {detail.films.length ? <ImagingPanel films={detail.films} /> : <EmptyNote>Buổi này không có phim chụp.</EmptyNote>}
        </Section>

        {detail.addenda.length > 0 && (
            <Section title="Nội dung bổ sung">
                <AddendumList addenda={detail.addenda} />
            </Section>
        )}
    </div>
);

// Popup "Xem chi tiết" of a previous visit, everything done that day: reason and notes, diagnoses, the sessions done with
// their procedures, the treatment plans and their progress, the prescription, the reviewed X-ray images and the addenda.
// visit: the row from PreviousVisitsCard ({ id, date, doctor }); the details are loaded when it opens.
const VisitDetailDialog = ({ queueId, visit, onClose }) => {
    const [result, setResult] = useState(null);
    const closeRef = useRef(null);

    useEffect(() => {
        let cancelled = false;
        getVisitDetail(queueId, visit.id).then((response) => {
            if (!cancelled) setResult(response);
        });
        return () => {
            cancelled = true;
        };
    }, [queueId, visit.id]);

    return (
        <Modal title={`Lần khám ${visit.date}`} description={visit.doctor} size="lg" onClose={onClose} initialFocusRef={closeRef}>
            {!result && (
                <div className="mt-5 flex flex-col gap-3" aria-hidden="true">
                    <div className="skeleton h-16" />
                    <div className="skeleton h-24" />
                    <div className="skeleton h-32" />
                </div>
            )}
            {result && !result.success && (
                <p role="alert" className="alert alert-danger mt-5">
                    {result.message}
                </p>
            )}
            {result?.success && <DetailBody detail={result.data} />}
            <div className="modal-actions">
                <button ref={closeRef} type="button" className="btn btn-secondary" onClick={onClose}>
                    Đóng
                </button>
            </div>
        </Modal>
    );
};

export default VisitDetailDialog;
