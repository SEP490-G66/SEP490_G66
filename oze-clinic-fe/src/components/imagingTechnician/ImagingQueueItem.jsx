import Avatar from "@/components/ui/Avatar";
import CalledAheadIcon from "@/components/examination/CalledAheadIcon";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { formatClock } from "@/utils/format";
import { IMAGING_QUEUE_STATUSES, IMAGING_REQUEST_STATUS_LABELS, imagingTypeLabel } from "@/utils/imagingRequest";
import { QUEUE_ENTRY_STATUS_LABELS } from "@/utils/messages";

// Where the patient is in the imaging queue, next to the order's status (being imaged shows as the order's own status)
const QUEUE_BADGES = [IMAGING_QUEUE_STATUSES.CALLED, IMAGING_QUEUE_STATUSES.ATTENDED, IMAGING_QUEUE_STATUSES.SKIPPED];

// "Phim quanh chóp · Răng 21"; with two orders "Phim quanh chóp · Răng 38 + Phim toàn cảnh (Panorama)".
const ordersText = (orders) =>
    orders.length === 1
        ? [imagingTypeLabel(orders[0].imagingType), orders[0].targetArea].filter(Boolean).join(" · ")
        : orders.map((order) => imagingTypeLabel(order.imagingType)).join(" + ");

// One patient in "Hàng chờ chụp". The queue API returns one row per order: the page groups the orders of a patient.
// item: { id, patientName, status (IMAGING_REQUEST_STATUSES), queueStatus (IMAGING_QUEUE_STATUSES), skipCount, priority, priorityReason, retake (a retake the
// doctor asked for), doctorName, createdAt, orders: [{ id, imagingType, targetArea }] }.
const ImagingQueueItem = ({ item, selected = false, onSelect }) => {
    const orders = item.orders ?? [];
    return (
        <li>
            <button
                type="button"
                aria-pressed={selected}
                onClick={() => onSelect?.(item.id)}
                className={cx(
                    "flex w-full cursor-pointer gap-3 border-b border-l-2 border-b-border px-4 py-3 text-left outline-none transition-colors focus-visible:shadow-focus",
                    selected ? "border-l-primary bg-primary-soft" : "border-l-transparent hover:bg-surface-tint",
                )}
            >
                <Avatar fullName={item.patientName} className={cx("shrink-0", selected ? "" : "avatar-soft")} />
                <span className="flex min-w-0 flex-1 flex-col gap-1">
                    <span className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1">
                        <span className="truncate font-semibold text-ink">{item.patientName}</span>
                        <CalledAheadIcon numbers={item.calledAheadOf} />
                        <StatusBadge status={item.status} labels={IMAGING_REQUEST_STATUS_LABELS} />
                        {QUEUE_BADGES.includes(item.queueStatus) && <StatusBadge status={item.queueStatus} labels={QUEUE_ENTRY_STATUS_LABELS} />}
                        {item.priority > 0 && !(item.retake && item.priority === 1 && !item.priorityReason) && (
                            <span className={cx("badge", item.priority >= 2 ? "badge-danger" : "badge-warning")} title={item.priorityReason ? `Lý do: ${item.priorityReason}` : undefined}>
                                {item.priority >= 2 ? "Khẩn cấp" : "Ưu tiên"}
                            </span>
                        )}
                        {item.retake && <span className="badge badge-warning">Chụp lại</span>}
                        {orders.length > 1 && <span className="badge badge-info">{orders.length} chỉ định</span>}
                    </span>
                    <span className="truncate text-body-sm text-body">{ordersText(orders)}</span>
                    <span className="num truncate text-caption text-muted">
                        {[item.doctorName, item.createdAt && `gửi ${formatClock(item.createdAt)}`, item.skipCount > 0 && `vắng ${item.skipCount} lần`]
                            .filter(Boolean)
                            .join(" · ")}
                    </span>
                </span>
            </button>
        </li>
    );
};

export default ImagingQueueItem;
