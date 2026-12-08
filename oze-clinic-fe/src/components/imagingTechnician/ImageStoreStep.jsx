import { imagingTypeLabel } from "@/utils/imagingRequest";

const full = (order) => order.images.length >= order.requiredImageCount;
const MANUAL_SOURCE = "Manual";
// A .dcm uploaded by hand is one OZE cannot read: there is no picture to show
const noPicture = (image) => image.source === MANUAL_SOURCE && /\.dcm$/i.test(image.fileName ?? "");

// "Kho ảnh": the pictures accepted for each received request of the patient. "Gửi bác sĩ" sends every request that has
// all its pictures; the others wait for more files.
// orders: received queue orders ({ id, imagingType, requiredImageCount, images }); urls: resultId → picture URL.
const ImageStoreStep = ({ orders, urls, busy, message, onMore, onSend }) => {
    const anyFull = orders.some(full);
    return (
        <div className="flex flex-col gap-4">
            <div>
                <h3 className="font-heading text-title text-ink">Kho ảnh</h3>
                <p className="num text-caption text-muted">
                    {orders.map((order) => `IR-${order.id}: ${order.images.length}/${order.requiredImageCount} ảnh`).join(" · ")}
                </p>
            </div>
            {orders.map((order) => (
                <section key={order.id} aria-label={`IR-${order.id}`} className="flex flex-col gap-2">
                    <h4 className="font-semibold text-ink">
                        IR-{order.id} · {imagingTypeLabel(order.imagingType)} · {order.images.length}/{order.requiredImageCount} ảnh
                    </h4>
                    {order.images.length ? (
                        <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4">
                            {order.images.map((image) => (
                                <li key={image.resultId} className="flex flex-col gap-1">
                                    <div className="grid aspect-4/3 place-items-center overflow-hidden rounded-lg bg-black">
                                        {noPicture(image) ? (
                                            <span className="text-caption text-white/70">Không xem trước được ảnh</span>
                                        ) : urls[image.resultId] ? (
                                            <img src={urls[image.resultId]} alt={image.fileName} className="size-full object-contain" />
                                        ) : (
                                            <span className="skeleton size-full" aria-hidden="true" />
                                        )}
                                    </div>
                                    {image.source === MANUAL_SOURCE && <span className="badge badge-neutral self-start">Tải thủ công</span>}
                                    <span className="truncate text-caption text-muted">{image.fileName}</span>
                                </li>
                            ))}
                        </ul>
                    ) : (
                        <p className="text-body-sm text-muted">Chưa có ảnh</p>
                    )}
                </section>
            ))}
            {message && (
                <p role="status" className="alert alert-success">
                    {message}
                </p>
            )}
            <div className="flex flex-wrap justify-end gap-3 border-t border-border pt-4">
                {!orders.every(full) && (
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onMore}>
                        Tải thêm file
                    </button>
                )}
                <button type="button" className="btn btn-primary" disabled={busy || !anyFull} onClick={onSend}>
                    {busy && <span className="btn-spinner" aria-hidden="true" />}
                    Gửi bác sĩ
                </button>
            </div>
        </div>
    );
};

export default ImageStoreStep;
