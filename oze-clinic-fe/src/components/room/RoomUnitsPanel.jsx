import { Armchair, Pencil, Plus, ScanLine } from "lucide-react";
import dentalChairImage from "@/assets/rooms/dental-chair.jpg";
import xrayMachineImage from "@/assets/rooms/xray-machine.png";
import { cx } from "@/utils/cx";
import { ROOM_STATUSES, ROOM_STATUS_OPTIONS, roomUsesMachines, roomUnitNoun } from "@/utils/constants/room";

const StatusBadge = ({ status }) => {
    const option = ROOM_STATUS_OPTIONS.find((item) => item.value === status);
    return option ? <span className={cx("badge", option.badge)}>{option.label}</span> : null;
};

const OccupancyLine = ({ unit }) => {
    if (unit.status !== ROOM_STATUSES.ACTIVE) return null;
    return unit.inUse ? (
        <p className="text-body-sm text-warning">Đang sử dụng</p>
    ) : (
        <p className="text-body-sm text-success">Đang trống</p>
    );
};

const UnitCard = ({ unit, imageSrc, onEdit }) => {
    const off = unit.status !== ROOM_STATUSES.ACTIVE;

    return (
        <li className="overflow-hidden rounded-lg border border-border bg-canvas">
            <div className={cx("relative flex h-48 items-center justify-center", off ? "bg-surface-muted" : "bg-primary-softer")}>
                <img
                    src={imageSrc}
                    alt=""
                    className={cx("h-40 w-auto max-w-[90%] object-contain", off && "opacity-45 grayscale")}
                    aria-hidden="true"
                />
                <div className="absolute left-3 top-3">
                    <StatusBadge status={unit.status} />
                </div>
                <div className="absolute right-3 top-3">
                    <button
                        type="button"
                        className="btn btn-secondary btn-icon size-8"
                        aria-label={`Chỉnh sửa ${unit.name}`}
                        title="Chỉnh sửa"
                        onClick={() => onEdit(unit)}
                    >
                        <Pencil className="size-4" aria-hidden="true" />
                    </button>
                </div>
            </div>
            <div className="flex flex-col gap-1.5 p-4">
                <div className="flex items-baseline justify-between gap-3">
                    <h3 className="cell-primary truncate">{unit.name}</h3>
                    <span className="whitespace-nowrap text-caption text-muted">{unit.code}</span>
                </div>
                <OccupancyLine unit={unit} />
                {unit.note ? <p className="text-body-sm text-muted">{unit.note}</p> : null}
            </div>
        </li>
    );
};

// Card grid of chairs or machines for one room (demo RoomUnits panel).
const RoomUnitsPanel = ({ room, units, loading, onAdd, onEdit }) => {
    const machines = roomUsesMachines(room.type);
    const noun = roomUnitNoun(room.type);
    const EmptyIcon = machines ? ScanLine : Armchair;
    const imageSrc = machines ? xrayMachineImage : dentalChairImage;
    const title = machines ? "Danh sách máy" : "Danh sách ghế";

    return (
        <section className="card-app flex flex-col gap-4">
            <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                    <h2 className="card-title">{title}</h2>
                </div>
                <button type="button" className="btn btn-secondary h-9" onClick={onAdd}>
                    <Plus className="size-4" aria-hidden="true" />
                    {`Thêm ${noun}`}
                </button>
            </div>

            {loading && (
                <ul className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3" aria-hidden="true">
                    {Array.from({ length: 3 }, (_, index) => (
                        <li key={index} className="overflow-hidden rounded-lg border border-border">
                            <div className="skeleton h-48 w-full rounded-none" />
                            <div className="flex flex-col gap-2 p-4">
                                <div className="skeleton h-4 w-2/3" />
                                <div className="skeleton h-3 w-1/3" />
                            </div>
                        </li>
                    ))}
                </ul>
            )}

            {!loading && units.length === 0 && (
                <div className="empty-state">
                    <EmptyIcon className="empty-state-icon" aria-hidden="true" />
                    <p className="empty-state-title">{`Phòng chưa có ${noun} nào`}</p>
                    <p className="empty-state-text">{`Bấm “Thêm ${noun}” để tạo ${noun} đầu tiên.`}</p>
                </div>
            )}

            {!loading && units.length > 0 && (
                <ul className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
                    {units.map((unit) => (
                        <UnitCard key={unit.id} unit={unit} imageSrc={imageSrc} onEdit={onEdit} />
                    ))}
                </ul>
            )}
        </section>
    );
};

export default RoomUnitsPanel;
