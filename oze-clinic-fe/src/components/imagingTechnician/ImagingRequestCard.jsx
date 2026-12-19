import { cx } from "@/utils/cx";
import { formatClock } from "@/utils/format";
import { imagingTypeLabel } from "@/utils/imagingRequest";

// Badge of one request: waiting to be received, or received with the pictures kept so far
const statusOf = (order) =>
    order.receivedAt
        ? { label: `Đang chụp · ${order.images.length}/${order.requiredImageCount} ảnh`, badge: "badge-info" }
        : { label: "Chờ chụp", badge: "badge-neutral" };

// "Chỉ định chụp của bác sĩ": every open request of the patient. A request that came after the others were received
// can be clicked to receive it (onReceive).
const ImagingRequestCard = ({ orders, onReceive }) => (
    <section aria-labelledby="imaging-requests-title" className="card-app flex flex-col gap-3 px-5 py-4">
        <h2 id="imaging-requests-title" className="font-heading text-body-md font-semibold text-ink">
            Chỉ định chụp của bác sĩ
        </h2>
        <ul className="flex flex-col gap-2">
            {orders.map((order) => {
                const status = statusOf(order);
                const waiting = !order.receivedAt;
                const content = (
                    <>
                        {/* basis-64: when the card is narrow the badges drop below the details instead of squeezing them */}
                        <span className="flex min-w-0 grow basis-64 flex-col gap-0.5">
                            <span className="font-semibold text-ink">
                                IR-{order.id} · {imagingTypeLabel(order.imagingType)}
                            </span>
                            <span className="text-body-sm text-ink">
                                {[order.targetArea, `${order.requiredImageCount} ảnh`, order.doctorName, order.createdAt && `gửi ${formatClock(order.createdAt)}`]
                                    .filter(Boolean)
                                    .join(" · ")}
                            </span>
                            {order.retakeReason && <span className="text-body-sm text-warning">Lý do chụp lại: {order.retakeReason}</span>}
                        </span>
                        <span className={cx("badge shrink-0", status.badge)}>{status.label}</span>
                        {order.isRetake && <span className="badge badge-warning shrink-0">Chụp lại</span>}
                        {order.receivedAt && (
                            <span className="num text-caption text-primary">
                                Tiếp nhận bởi {[order.receivedByName, formatClock(order.receivedAt)].filter(Boolean).join(" · ")}
                            </span>
                        )}
                    </>
                );
                const className = "flex w-full flex-wrap items-center gap-3 rounded-lg border border-border px-4 py-3 text-left";
                return (
                    <li key={order.id}>
                        {waiting && onReceive ? (
                            <button type="button" className={cx(className, "cursor-pointer hover:border-primary hover:bg-surface-tint")} onClick={onReceive}>
                                {content}
                            </button>
                        ) : (
                            <div className={className}>{content}</div>
                        )}
                    </li>
                );
            })}
        </ul>
    </section>
);

export default ImagingRequestCard;
