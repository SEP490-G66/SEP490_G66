import { useState } from "react";
import { CheckCircle2, ChevronLeft, Pencil } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import RoomFormPopup from "@/components/popup/room/RoomFormPopup";
import useAsync from "@/hooks/useAsync";
import { getRoomById } from "@/services/roomService";
import { cx } from "@/utils/cx";
import { roomStatusOption, roomTypeLabel } from "@/utils/constants/room";
import { ROUTES } from "@/utils/routes";

const StatusBadge = ({ status }) => {
    const option = roomStatusOption(status);
    return option ? <span className={cx("badge", option.badge)}>{option.label}</span> : null;
};

const FreeSlotsPill = ({ room }) => {
    const free = room.freeSlotCount;
    const total = room.slotCount;
    const tone = free > 0 ? "bg-success-soft text-success" : "bg-neutral-soft text-neutral";

    return (
        <span
            className={cx("inline-flex items-center gap-1 whitespace-nowrap rounded-full px-2.5 py-0.5 text-caption", tone)}
            title="Slot trống / tổng slot của phòng"
        >
            <span className="num font-semibold">{free}</span>
            <span>/</span>
            <span className="num">{total}</span>
            <span>slot trống</span>
        </span>
    );
};

// Keyed by roomId so notice / dialog reset when navigating between rooms (no setState-in-effect).
const RoomDetailView = ({ roomId }) => {
    const [reloadKey, setReloadKey] = useState(0);
    const [dialog, setDialog] = useState(false);
    const [notice, setNotice] = useState(null);

    const { loading: roomLoading, value: roomResult } = useAsync(() => getRoomById(roomId), [roomId, reloadKey]);

    const room = roomResult?.success ? roomResult.data : null;
    const roomError = roomResult && !roomResult.success ? roomResult.errors?.form ?? roomResult.message : null;

    const handleSaved = (message) => {
        setDialog(false);
        setNotice(message);
        setReloadKey((current) => current + 1);
    };

    if (!roomLoading && roomError) {
        return (
            <div className="flex flex-col gap-6">
                <div className="flex items-center gap-3">
                    <Link
                        to={ROUTES.ADMIN_ROOMS}
                        className="btn btn-secondary btn-icon size-8"
                        aria-label="Quay lại Phòng"
                        title="Quay lại Phòng"
                    >
                        <ChevronLeft className="size-4" aria-hidden="true" />
                    </Link>
                    <Breadcrumb items={[{ label: "Phòng", href: ROUTES.ADMIN_ROOMS }, { label: "Không tìm thấy" }]} />
                </div>
                <p role="alert" className="alert alert-danger">
                    {roomError}
                </p>
            </div>
        );
    }

    return (
        <div className="flex flex-col gap-6">
            <div className="flex flex-col gap-3">
                <div className="flex items-center gap-3">
                    <Link
                        to={ROUTES.ADMIN_ROOMS}
                        className="btn btn-secondary btn-icon size-8"
                        aria-label="Quay lại Phòng"
                        title="Quay lại Phòng"
                    >
                        <ChevronLeft className="size-4" aria-hidden="true" />
                    </Link>
                    <Breadcrumb
                        items={[
                            { label: "Phòng", href: ROUTES.ADMIN_ROOMS },
                            { label: roomLoading ? "…" : room?.name ?? "Phòng" },
                        ]}
                    />
                </div>
                <div className="flex flex-wrap items-start justify-between gap-4">
                    <div className="min-w-0">
                        {roomLoading ? (
                            <>
                                <div className="skeleton h-8 w-56" />
                                <div className="skeleton mt-2 h-4 w-40" />
                                <div className="mt-3 flex gap-3">
                                    <div className="skeleton h-6 w-24 rounded-full" />
                                    <div className="skeleton h-6 w-28 rounded-full" />
                                </div>
                            </>
                        ) : (
                            room && (
                                <>
                                    <h1 className="page-title">{room.name}</h1>
                                    <p className="page-description">
                                        {roomTypeLabel(room.type)} · {room.floor || "Chưa có tầng"}
                                    </p>
                                    <div className="mt-3 flex flex-wrap items-center gap-3">
                                        <StatusBadge status={room.status} />
                                        <FreeSlotsPill room={room} />
                                    </div>
                                </>
                            )
                        )}
                    </div>
                    {room && (
                        <button
                            type="button"
                            className="btn btn-secondary"
                            onClick={() => setDialog(true)}
                        >
                            <Pencil className="size-4" aria-hidden="true" />
                            Chỉnh sửa
                        </button>
                    )}
                </div>
            </div>

            <div role="status">
                {notice && (
                    <p className="alert alert-success">
                        <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                        <span className="flex-1">{notice}</span>
                        <button type="button" className="btn btn-link h-auto text-caption" onClick={() => setNotice(null)}>
                            Đóng
                        </button>
                    </p>
                )}
            </div>

            {room && (
                <section className="rounded-xl border border-border bg-surface p-5">
                    <h2 className="text-label font-semibold text-ink">Thông tin phòng</h2>
                    <dl className="mt-4 grid gap-4 sm:grid-cols-2">
                        <div>
                            <dt className="text-caption text-muted">Số slot</dt>
                            <dd className="mt-1 num text-body text-ink">{room.slotCount}</dd>
                        </div>
                        <div>
                            <dt className="text-caption text-muted">Slot trống</dt>
                            <dd className="mt-1 num text-body text-ink">{room.freeSlotCount}</dd>
                        </div>
                        <div className="sm:col-span-2">
                            <dt className="text-caption text-muted">Mô tả</dt>
                            <dd className="mt-1 text-body text-ink">{room.description || "—"}</dd>
                        </div>
                    </dl>
                </section>
            )}

            {dialog && room && (
                <RoomFormPopup room={room} onClose={() => setDialog(false)} onSaved={handleSaved} />
            )}
        </div>
    );
};

const RoomDetail = () => {
    const { roomId } = useParams();
    return <RoomDetailView key={roomId} roomId={roomId} />;
};

export default RoomDetail;
