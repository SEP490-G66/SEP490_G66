import { useState } from "react";
import Modal from "@/components/ui/Modal";
import { planSummary } from "@/utils/examination";
import { formatNumber } from "@/utils/format";

const money = (amount) => `${formatNumber(amount)} ₫`;

// "Bệnh nhân đồng ý làm dịch vụ nào?" before the plan is saved: every service of the plan starts ticked; the doctor unticks
// the ones the patient refused. Only the ticked services go to the desk to be paid; the others are recorded as refused.
// titleOf(service) -> the name shown for it. onConfirm receives the ids of the ticked services.
const PlanConsentDialog = ({ services = [], titleOf = (service) => service.name, busy = false, onConfirm, onClose }) => {
    const [accepted, setAccepted] = useState(() => services.map((service) => service.id));
    const summary = planSummary(services);
    const total = summary.perService.filter((item) => accepted.includes(item.id)).reduce((sum, item) => sum + item.cost, 0);

    const toggle = (id) => setAccepted((current) => (current.includes(id) ? current.filter((item) => item !== id) : [...current, id]));

    return (
        <Modal title="Bệnh nhân đồng ý làm dịch vụ nào?" description="Bỏ chọn dịch vụ bệnh nhân không đồng ý làm." onClose={onClose} closeDisabled={busy}>
            <ul className="mt-4 flex flex-col divide-y divide-border rounded-lg border border-border">
                {services.map((service, index) => (
                    <li key={service.id}>
                        <label className="flex min-h-11 cursor-pointer items-center gap-3 px-3 py-2.5">
                            <input
                                type="checkbox"
                                className="size-4 shrink-0"
                                checked={accepted.includes(service.id)}
                                disabled={busy}
                                onChange={() => toggle(service.id)}
                            />
                            <span className="min-w-0 flex-1">
                                <span className="block font-semibold text-ink">{titleOf(service)}</span>
                                <span className="num block text-caption text-muted">{service.sessions.length} buổi điều trị</span>
                            </span>
                            <span className="num shrink-0 font-semibold text-ink">{money(summary.perService[index].cost)}</span>
                        </label>
                    </li>
                ))}
            </ul>
            <p className="mt-3 flex items-baseline justify-between gap-3 rounded-lg bg-surface-tint px-3 py-2.5">
                <span className="font-medium text-body">Tổng dịch vụ bệnh nhân đồng ý</span>
                <span className="num font-semibold text-ink">{money(total)}</span>
            </p>
            {!accepted.length && <p className="mt-2 text-caption text-danger">Chọn ít nhất 1 dịch vụ bệnh nhân đồng ý làm.</p>}
            <div className="-mx-5 mt-5 flex flex-wrap justify-end gap-3 border-t border-border px-5 pt-4 sm:-mx-6 sm:px-6">
                <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                    Huỷ
                </button>
                <button type="button" className="btn btn-primary" disabled={busy || !accepted.length} onClick={() => onConfirm(accepted)}>
                    {busy && <span className="btn-spinner" aria-hidden="true" />}
                    Lưu kế hoạch điều trị
                </button>
            </div>
        </Modal>
    );
};

export default PlanConsentDialog;
