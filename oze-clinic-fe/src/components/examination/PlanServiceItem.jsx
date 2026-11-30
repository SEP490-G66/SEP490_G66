import { useId } from "react";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, Trash2 } from "lucide-react";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { parseMoney, sessionsCost } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import { PLAN_SERVICE_STATUS } from "@/utils/messages";
import PlanSessionForm from "./PlanSessionForm";

const money = (amount) => (amount == null ? "—" : `${formatNumber(amount)} ₫`);

const MoveButton =({ icon: Icon, label, disabled, onClick }) => (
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

const isFixed = (session) => session.status === "done" || Boolean(session.lockReason);

// One service of the plan, in treatment order. Header: the type's name as the title ("Điều trị tủy răng"), the service
// and its price list price under it ("Nha khoa tổng quát · 1.500.000 ₫"), then "2 buổi · 1.500.000 ₫" and the status.
// Expanded: "Loại dịch vụ" (chosen once for all the sessions; the type the patient booked, or the type of a session already
// done or locked, is only shown), "Đơn giá" (the price list price, not changed here) and "Chi phí dự kiến" (the cost of
// the service as a whole: the price list price unless the doctor types another), its sessions and "+ Thêm buổi điều trị".
// price: the price list price (null = not known / no type yet); groupName: the service's own name.
// errors: { service?: message, type?: message, sessions: { [sessionId]: {...} } } from validatePlan.
// onRemove: takes the service out of the plan (not given once a session is done or started).
const PlanServiceItem = ({
    index,
    service,
    typeOptions,
    price,
    groupName,
    expanded = false,
    errors = {},
    canMoveUp,
    canMoveDown,
    onToggle,
    onMoveUp,
    onMoveDown,
    onRemove,
    onChangeType,
    onChangeCost,
    onAddSession,
    onChangeSession,
    onMoveSession,
    onRemoveSession,
}) => {
    const panelId = useId();
    const typeId = useId();
    const typeErrorId = useId();
    const costId = useId();
    const priceId = useId();
    const ToggleIcon = expanded ? ChevronDown : ChevronRight;
    const hasErrors = Boolean(errors.service) || Boolean(errors.type) || Object.keys(errors.sessions ?? {}).length > 0;
    const type = typeOptions.find((option) => option.id === service.typeId);
    // The booked type, or one a done or locked session already has, stays as it is
    const typeFixed = Boolean(type) && (service.typeLocked || service.sessions.some(isFixed));
    const title = type?.name ?? groupName;
    const subtitle = [typeOptions.length ? (type ? groupName : "Chưa chọn loại dịch vụ") : null, price == null ? null : money(price)].filter(Boolean).join(" · ");
    const cost = service.costManual ? service.cost : price;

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
                        <span className="font-semibold text-ink">{title}</span>
                        <StatusBadge status={service.status} labels={PLAN_SERVICE_STATUS} />
                    </span>
                    {subtitle && <span className="num block text-caption text-body">{subtitle}</span>}
                    <span className="num block text-caption text-muted">
                        {service.sessions.length} buổi · {money(sessionsCost(service.sessions))}
                        {hasErrors && !expanded && <span className="text-danger"> · Còn thông tin chưa nhập</span>}
                    </span>
                </button>
                <MoveButton icon={ArrowUp} label={`Đưa ${title} lên trước`} disabled={!canMoveUp} onClick={onMoveUp} />
                <MoveButton icon={ArrowDown} label={`Đưa ${title} xuống sau`} disabled={!canMoveDown} onClick={onMoveDown} />
                {onRemove && <MoveButton icon={Trash2} label={`Bỏ ${title} khỏi kế hoạch`} onClick={onRemove} />}
                <button
                    type="button"
                    className="grid size-8 shrink-0 cursor-pointer place-items-center rounded-md text-muted outline-none hover:bg-surface-tint focus-visible:shadow-focus"
                    aria-label={expanded ? `Thu gọn ${title}` : `Mở ${title}`}
                    aria-expanded={expanded}
                    aria-controls={panelId}
                    onClick={onToggle}
                >
                    <ToggleIcon className="size-5" aria-hidden="true" />
                </button>
            </div>

            {expanded && (
                <div id={panelId} className="flex flex-col gap-3 p-4">
                    {typeOptions.length > 0 && !typeFixed && (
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
                    )}
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                        <div className="field">
                            <label htmlFor={priceId} className="label">
                                Đơn giá
                            </label>
                            <input id={priceId} className="input num" value={money(price)} readOnly disabled />
                            <p className="text-caption text-muted">Theo bảng giá dịch vụ</p>
                        </div>
                        <div className="field">
                            <label htmlFor={costId} className="label">
                                Chi phí dự kiến
                            </label>
                            <div className="relative">
                                <input
                                    id={costId}
                                    className="input num pr-8"
                                    inputMode="numeric"
                                    placeholder="0"
                                    value={cost == null ? "" : formatNumber(cost)}
                                    onChange={(event) => onChangeCost(parseMoney(event.target.value))}
                                />
                                <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-muted">
                                    ₫
                                </span>
                            </div>
                            <p className="text-caption text-muted">
                                {service.costManual && price != null ? (
                                    <>
                                        Đã sửa ·{" "}
                                        <button type="button" className="cursor-pointer text-primary underline-offset-2 hover:underline" onClick={() => onChangeCost(null)}>
                                            Dùng lại đơn giá
                                        </button>
                                    </>
                                ) : (
                                    "Cho cả dịch vụ, chia đều cho các buổi"
                                )}
                            </p>
                        </div>
                    </div>
                    {service.sessions.map((session, sessionIndex) => {
                        // A session done, being done or cancelled stays in its place, and nothing moves past it
                        const canMove = (offset) => {
                            const other = service.sessions[sessionIndex + offset];
                            return Boolean(other) && !isFixed(session) && !isFixed(other);
                        };
                        return (
                            <PlanSessionForm
                                key={session.id}
                                index={sessionIndex}
                                session={session}
                                errors={errors.sessions?.[session.id]}
                                onChange={(changes) => onChangeSession(session.id, changes)}
                                onMoveUp={canMove(-1) ? () => onMoveSession(sessionIndex, -1) : undefined}
                                onMoveDown={canMove(1) ? () => onMoveSession(sessionIndex, 1) : undefined}
                                onRemove={() => onRemoveSession(session.id)}
                            />
                        );
                    })}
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
