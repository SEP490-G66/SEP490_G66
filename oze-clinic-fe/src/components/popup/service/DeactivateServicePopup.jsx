import { useEffect, useState } from "react";
import { AlertTriangle, CalendarClock } from "lucide-react";
import Modal from "@/components/ui/Modal";
import { deactivateService, deactivateServiceType, getServiceDeactivationImpact } from "@/services/serviceManagementService";
import { SERVICE_DEACTIVATION_TEXT } from "@/utils/messages";

// "Ngưng hoạt động" confirmation of a service, or of one type of it when serviceType is given. The change is
// immediate. A service may be turned off while booked appointments use it: their count is shown first, the
// appointments stay as they are and the desk and patients are notified. A type is still refused by the backend
// while unfinished appointments use it, and the reason is shown here.
// onSaved(message) runs after the service or type is turned off.
const DeactivateServicePopup = ({ service, serviceType, onClose, onSaved }) => {
    const [error, setError] = useState(null);
    const [saving, setSaving] = useState(false);
    // Service only: { status: "loading" | "ready" | "error", count }
    const [impact, setImpact] = useState(() => (serviceType ? null : { status: "loading", count: 0 }));

    const serviceId = service?.id;
    useEffect(() => {
        if (serviceType) return undefined;
        const controller = new AbortController();
        getServiceDeactivationImpact(serviceId, { signal: controller.signal }).then((response) => {
            if (controller.signal.aborted || response.aborted) return;
            setImpact(response.success ? { status: "ready", count: response.data?.upcomingAppointmentCount ?? 0 } : { status: "error", count: 0 });
        });
        return () => controller.abort();
    }, [serviceId, serviceType]);

    const hasUpcoming = impact?.status === "ready" && impact.count > 0;
    // The manager must see the count before turning a service off
    const blocked = impact != null && impact.status !== "ready";

    const handleConfirm = async () => {
        setSaving(true);
        setError(null);
        const response = serviceType ? await deactivateServiceType(serviceType) : await deactivateService(service.id);
        setSaving(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        onSaved(response.message);
    };

    const item = serviceType ?? service;

    return (
        <Modal
            title={serviceType ? "Ngưng hoạt động loại dịch vụ" : "Ngưng hoạt động dịch vụ"}
            description={`${item.code} · ${item.name}`}
            onClose={onClose}
            closeDisabled={saving}
        >
            <div className="mt-6 flex flex-col gap-4">
                {error && (
                    <p role="alert" className="alert alert-danger">
                        {error}
                    </p>
                )}
                {impact?.status === "loading" && (
                    <p className="text-body-sm text-muted" aria-live="polite">
                        {SERVICE_DEACTIVATION_TEXT.LOADING}
                    </p>
                )}
                {impact?.status === "error" && (
                    <p role="alert" className="alert alert-danger">
                        {SERVICE_DEACTIVATION_TEXT.LOAD_ERROR}
                    </p>
                )}
                {impact?.status === "ready" &&
                    (hasUpcoming ? (
                        <div role="alert" className="alert alert-danger">
                            <CalendarClock className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                            <div className="flex flex-col gap-1">
                                <p className="font-semibold">{SERVICE_DEACTIVATION_TEXT.UPCOMING(impact.count)}</p>
                                <p>{SERVICE_DEACTIVATION_TEXT.UPCOMING_FOLLOW_UP}</p>
                            </div>
                        </div>
                    ) : (
                        <p className="text-body-sm text-muted">{SERVICE_DEACTIVATION_TEXT.NO_UPCOMING}</p>
                    ))}
                <div className="alert alert-warning border-0">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                    <ul className="flex list-disc flex-col gap-1.5 pl-4 text-body">
                        <li>{serviceType ? "Loại dịch vụ" : "Dịch vụ"} ngưng hoạt động ngay và không còn hiển thị khi đặt lịch.</li>
                        {!serviceType && service.typeCount > 0 && <li>Các loại của dịch vụ này cũng không đặt lịch được nữa.</li>}
                        {serviceType ? (
                            <li>Chỉ ngưng được khi không còn lịch hẹn chưa hoàn thành. Hoá đơn và lịch sử khám vẫn giữ nguyên.</li>
                        ) : (
                            <li>Lịch hẹn đã đặt, hoá đơn và lịch sử khám vẫn giữ nguyên.</li>
                        )}
                        <li>Có thể kích hoạt lại bất cứ lúc nào.</li>
                    </ul>
                </div>

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="button" className="btn btn-danger" disabled={saving || blocked} onClick={handleConfirm}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        {hasUpcoming ? SERVICE_DEACTIVATION_TEXT.CONFIRM_WITH_UPCOMING : "Ngưng hoạt động"}
                    </button>
                </div>
            </div>
        </Modal>
    );
};

export default DeactivateServicePopup;
