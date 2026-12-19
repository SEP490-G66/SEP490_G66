import { imagingTypeLabel } from "@/utils/imagingRequest";

const isFull = (order) => order.images.length >= order.requiredImageCount;
const MANUAL_SOURCE = "Manual";
// A .dcm uploaded by hand is one OZE cannot read: there is no picture to show
const noPicture = (image) => image.source === MANUAL_SOURCE && /\.dcm$/i.test(image.fileName ?? "");

// "Ảnh chụp": the pictures kept (after "Đối chiếu") for each received request of the patient. Until the request is sent
// to the doctor a picture can be removed (onDelete) and another one uploaded; a request still missing pictures offers
// the manual upload for it (onManual).
// orders: received queue orders ({ id, imagingType, targetArea, requiredImageCount, images }); urls: resultId → picture URL.
const ImageStoreStep = ({ orders, urls, busy, onDelete, onManual }) => (
    <div className="flex flex-col gap-4">
        {orders.map((order) => (
            <section key={order.id} aria-label={`IR-${order.id}`} className="flex flex-col gap-3 rounded-lg border border-border px-4 py-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <h4 className="font-semibold text-ink">
                        IR-{order.id} · {[imagingTypeLabel(order.imagingType), order.targetArea].filter(Boolean).join(" · ")}
                    </h4>
                    <span className={isFull(order) ? "badge badge-success" : "badge badge-neutral"}>
                        {order.images.length}/{order.requiredImageCount} ảnh
                    </span>
                </div>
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
                                <div className="flex items-center justify-between gap-2">
                                    <span className="min-w-0 truncate text-caption text-muted">{image.fileName}</span>
                                    <button
                                        type="button"
                                        className="btn btn-link h-auto shrink-0 text-caption text-danger"
                                        disabled={busy}
                                        onClick={() => onDelete(order, image)}
                                    >
                                        Xoá
                                    </button>
                                </div>
                            </li>
                        ))}
                    </ul>
                ) : (
                    <p className="text-body-sm text-muted">Chưa có ảnh</p>
                )}
                {!isFull(order) && (
                    <div>
                        <button type="button" className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onManual(order)}>
                            Tải ảnh thủ công
                        </button>
                    </div>
                )}
            </section>
        ))}
    </div>
);

export default ImageStoreStep;
