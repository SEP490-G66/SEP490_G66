import { useState } from "react";
import { CheckCircle2, ChevronLeft } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import RoomUnitFormPopup from "@/components/popup/room/RoomUnitFormPopup";
import RoomUnitsPanel from "@/components/room/RoomUnitsPanel";
import useAsync from "@/hooks/useAsync";
import { getRoomById, getRoomUnits } from "@/services/roomService";
import { cx } from "@/utils/cx";
import { ROOM_STATUS_OPTIONS, roomSlotLabel, roomTypeLabel, roomUnitNoun } from "@/utils/constants/room";
import { ROUTES } from "@/utils/routes";

const StatusBadge = ({ status }) => {
    const option = ROOM_STATUS_OPTIONS.find((item) => item.value === status);
    return option ? <span className={cx("badge", option.badge)}>{option.label}</span> : null;
};

// Free / total Active units; tone follows whether any slot is free (demo roomSlotsLine).
const FreeSlotsPill = ({ room }) => {
    const free = room.freeUnitCount;
    const total = room.activeUnitCount;
    const noun = roomUnitNoun(room.type);
    const label = roomSlotLabel(room.type);
    const tone = free > 0 ? "bg-success-soft text-success" : "bg-neutral-soft text-neutral";

    return (
        <span
            className={cx("inline-flex items-center gap-1 whitespace-nowrap rounded-full px-2.5 py-0.5 text-caption", tone)}
            title={`Số ${noun} trống / tổng ${noun} đang hoạt động`}
        >
            <span className="num font-semibold">{free}</span>
            <span>/</span>
            <span className="num">{total}</span>
            <span>{label}</span>
        </span>
    );
};

// Keyed by roomId so notice / dialog reset when navigating between rooms (no setState-in-effect).
const RoomDetailView = ({ roomId }) => {
    const [reloadKey, setReloadKey] = useState(0);
    const [dialog, setDialog] = useState(null);
    const [notice, setNotice] = useState(null);

    const { loading: roomLoading, value: roomResult } = useAsync(() => getRoomById(roomId), [roomId, reloadKey]);
    const { loading: unitsLoading, value: unitsResult } = useAsync(() => getRoomUnits(roomId), [roomId, reloadKey]);

    const room = roomResult?.success ? roomResult.data : null;
    const units = unitsResult?.success ? unitsResult.data : [];
    const roomError = roomResult && !roomResult.success ? roomResult.errors?.form ?? roomResult.message : null;
    const unitsError = unitsResult && !unitsResult.success ? unitsResult.errors?.form ?? unitsResult.message : null;

    const handleSaved = (message) => {
        setDialog(null);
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
                {unitsError && (
                    <p className="alert alert-danger" role="alert">
                        {unitsError}
                    </p>
                )}
            </div>

            {room && (
                <RoomUnitsPanel
                    room={room}
                    units={units}
                    loading={unitsLoading}
                    onAdd={() => setDialog({ unit: null })}
                    onEdit={(unit) => setDialog({ unit })}
                />
            )}

            {dialog && room && (
                <RoomUnitFormPopup
                    room={room}
                    unit={dialog.unit}
                    onClose={() => setDialog(null)}
                    onSaved={handleSaved}
                />
            )}
        </div>
    );
};

const RoomDetail = () => {
    const { roomId } = useParams();
    return <RoomDetailView key={roomId} roomId={roomId} />;
};

export default RoomDetail;
