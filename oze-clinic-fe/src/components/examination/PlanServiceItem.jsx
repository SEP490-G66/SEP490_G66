import { useId } from "react";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, Trash2 } from "lucide-react";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { sessionsCost } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import { PLAN_SERVICE_STATUS } from "@/utils/messages";
import PlanSessionForm from "./PlanSessionForm";

const MoveButton = ({ icon: Icon, label, disabled, onClick }) => (
    <button
        type="button"
        className="btn btn-secondary btn-icon size-8 shrink-0"
        aria-label={label}
        title={label}
        disabled={disabled}
        onClick={onClick}
    >
        <Icon className="size-4" aria-hidden="true" />
    </button>
);

// One service of the plan, in treatment order. Collapsed: name, type, status, "2 buổi · 800.000 ₫".
// Expanded: "Loại dịch vụ" (chosen once for all the sessions; the type the patient booked, or the type of a session
// already done or locked, is only shown), its sessions (PlanSessionForm) and "+ Thêm buổi điều trị".
// errors: { service?: message, type?: message, sessions: { [sessionId]: {...} } } from validatePlan.
// onRemove: takes the service out of the plan (only given for a service the doctor added).
const PlanServiceItem = ({
    index,
    service,
    typeOptions,
    expanded = false,
    errors = {},
    canMoveUp,
    canMoveDown,
    onToggle,
    onMoveUp,
    onMoveDown,
    onRemove,
    onChangeType,
    onAddSession,
    onChangeSession,
    onRemoveSession,
}) => {
    const panelId = useId();
    const typeId = useId();
    const typeErrorId = useId();
    const ToggleIcon = expanded ? ChevronDown : ChevronRight;
    const hasErrors = Boolean(errors.service) || Boolean(errors.type) || Object.keys(errors.sessions ?? {}).length > 0;
    const type = typeOptions.find((option) => option.id === service.typeId);
    // The booked type, or one a done or locked session already has, stays as it is
    const typeFixed = Boolean(type) && (service.typeLocked || service.sessions.some((session) => session.lockReason || session.status === "done"));

    return (
        <li className={cx("overflow-hidden rounded-[10px] border", expanded ? "border-primary" : hasErrors ? "border-danger" : "border-border")}>
            <div className={cx("flex items-center gap-3 px-4 py-3", expanded && "border-b border-primary/30 bg-primary-softer")}>
                <span className="num grid size-7 shrink-0 place-items-center rounded-full bg-primary text-caption font-semibold text-on-primary">{index + 1}</span>
                <button
                    type="button"
                    aria-expanded={expanded}
                    aria-controls={panelId}
                    className="min-w-0 flex-1 cursor-pointer rounded text-left outline-none focus-visible:shadow-focus"
                    onClick={onToggle}
                >
                    <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                        <span className="font-semibold text-ink">{service.name}</span>
                        {/* A booked service's name already says its type ("Nha khoa tổng quát - Trám răng") */}
                        {type && !service.name.includes(type.name) && <span className="text-body-sm text-body">· {type.name}</span>}
                        <StatusBadge status={service.status} labels={PLAN_SERVICE_STATUS} />
                    </span>
                    <span className="num block text-caption text-muted">
                        {service.sessions.length} buổi · {formatNumber(sessionsCost(service.sessions))} ₫
                        {hasErrors && !expanded && <span className="text-danger"> · Còn thông tin chưa nhập</span>}
                    </span>
                </button>
                <MoveButton icon={ArrowUp} label={`Đưa ${service.name} lên trước`} disabled={!canMoveUp} onClick={onMoveUp} />
                <MoveButton icon={ArrowDown} label={`Đưa ${service.name} xuống sau`} disabled={!canMoveDown} onClick={onMoveDown} />
                {onRemove && <MoveButton icon={Trash2} label={`Bỏ ${service.name} khỏi kế hoạch`} onClick={onRemove} />}
                <button
                    type="button"
                    className="grid size-8 shrink-0 cursor-pointer place-items-center rounded-md text-muted outline-none hover:bg-surface-tint focus-visible:shadow-focus"
                    aria-label={expanded ? `Thu gọn ${service.name}` : `Mở ${service.name}`}
                    aria-expanded={expanded}
                    aria-controls={panelId}
                    onClick={onToggle}
                >
                    <ToggleIcon className="size-5" aria-hidden="true" />
                </button>
            </div>

            {expanded && (
                <div id={panelId} className="flex flex-col gap-3 p-4">
                    {typeOptions.length > 0 &&
                        (typeFixed ? (
                            <p className="text-body-sm text-body">
                                Loại dịch vụ: <b className="text-ink">{type.name}</b> · <span className="num">{formatNumber(type.price)} ₫</span>
                            </p>
                        ) : (
                            <div className="field">
                                <label htmlFor={typeId} className="label">
                                    Loại dịch vụ
                                    <span className="text-danger-solid"> *</span>
                                </label>
                                <select
                                    id={typeId}
                                    className="input"
                                    value={service.typeId ?? ""}
                                    aria-invalid={errors.type ? true : undefined}
                                    aria-describedby={errors.type ? typeErrorId : undefined}
                                    onChange={(event) => onChangeType(event.target.value)}
                                >
                                    <option value="">Chọn loại dịch vụ</option>
                                    {typeOptions.map((option) => (
                                        <option key={option.id} value={option.id}>
                                            {option.name} · {formatNumber(option.price)} ₫
                                        </option>
                                    ))}
                                </select>
                                {errors.type && (
                                    <p id={typeErrorId} className="error-text">
                                        {errors.type}
                                    </p>
                                )}
                            </div>
                        ))}
                    {service.sessions.map((session, sessionIndex) => (
                        <PlanSessionForm
                            key={session.id}
                            index={sessionIndex}
                            session={session}
                            errors={errors.sessions?.[session.id]}
                            onChange={(changes) => onChangeSession(session.id, changes)}
                            onRemove={() => onRemoveSession(session.id)}
                        />
                    ))}
                    {errors.service && <p className="error-text">{errors.service}</p>}
                    <button
                        type="button"
                        className="flex h-11 cursor-pointer items-center justify-center rounded-[10px] border border-dashed border-primary text-body-sm font-medium text-primary outline-none hover:bg-primary-softer focus-visible:shadow-focus"
                        onClick={onAddSession}
                    >
                        + Thêm buổi điều trị
                    </button>
                </div>
            )}
        </li>
    );
};

export default PlanServiceItem;
