import { useId } from "react";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, RotateCcw, Trash2 } from "lucide-react";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { PLAN_QUANTITY, sessionsCost, sessionsOverPrice } from "@/utils/examination";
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
// under it ("Nha khoa tổng quát"), then "2 buổi · 1.500.000 ₫" and the status.
// Expanded: "Loại dịch vụ" (chosen once for all the sessions; the type the patient booked, or the type of a session already
// done or locked, is only shown), "Số lượng" (how many times: teeth pulled, teeth filled...), "Chi phí dự kiến" (read only: the type's
// price × the quantity, from the price list), its sessions and "+ Thêm buổi điều trị".
// price: the service's cost from the price list (null = not known / no type yet); groupName: the service's own name.
// errors: { service?, type?, quantity?: message, sessions: { [sessionId]: {...} } } from validatePlan.
// onRemove: takes the service out of the plan (not given once a session is done or started).
// template: the service's treatment template [{ content, percent }]; onRefill: fills the sessions in again from it (not
// given once a session is done or started, or when the service has no template).
const PlanServiceItem = ({
    index,
    service,
    typeOptions,
    price,
    groupName,
    template = [],
    expanded = false,
    errors = {},
    canMoveUp,
    canMoveDown,
    onToggle,
    onMoveUp,
    onMoveDown,
    onRemove,
    onRefill,
    onChangeType,
    onChangeQuantity,
    onAddSession,
    onChangeSession,
    onMoveSession,
    onRemoveSession,
}) => {
    const panelId = useId();
    const typeId = useId();
    const typeErrorId = useId();
    const costId = useId();
    const quantityId = useId();
    const quantityErrorId = useId();
    const ToggleIcon = expanded ? ChevronDown : ChevronRight;
    const hasErrors = Boolean(errors.service) || Boolean(errors.type) || Boolean(errors.quantity) || Object.keys(errors.sessions ?? {}).length > 0;
    const type = typeOptions.find((option) => option.id === service.typeId);
    // The booked type, or one a done or locked session already has, stays as it is
    const typeFixed = Boolean(type) && (service.typeLocked || service.sessions.some(isFixed));
    const title = type?.name ?? groupName;
    const subtitle = typeOptions.length ? (type ? groupName : "Chưa chọn loại dịch vụ") : null;
    // The sessions' costs together, against the service's price: a warning as soon as they go over it
    const planned = sessionsCost(service.sessions);
    const over = sessionsOverPrice(service, price);
    // Every open session still has the template's share: the split shown is the template's
    const open = service.sessions.filter((session) => !isFixed(session));
    const fromTemplate = template.length > 0 && open.length > 0 && open.every((session) => session.percent != null && !session.costEdited);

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
                        {service.sessions.length} buổi · {money(planned)}
                        {over > 0 && <span className="font-semibold text-danger"> · Vượt giá dịch vụ {money(over)}</span>}
                        {hasErrors && !expanded && <span className="text-danger"> · Còn thông tin chưa nhập</span>}
                    </span>
                </button>
                <MoveButton icon={ArrowUp} label={`Đưa ${title} lên trước`} disabled={!canMoveUp} onClick={onMoveUp} />
                <MoveButton icon={ArrowDown} label={`Đưa ${title} xuống sau`} disabled={!canMoveDown} onClick={onMoveDown} />
                {onRemove && <MoveButton icon={Trash2} label={`Bỏ ${title} khỏi phương án`} onClick={onRemove} />}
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
                        {(
                            <div className="field">
                                <label htmlFor={quantityId} className="label">
                                    Số lượng
                                    <span className="text-danger-solid"> *</span>
                                </label>
                                <input
                                    id={quantityId}
                                    type="number"
                                    className="input num"
                                    min={PLAN_QUANTITY.MIN}
                                    max={PLAN_QUANTITY.MAX}
                                    step={1}
                                    value={service.quantity ?? ""}
                                    aria-invalid={errors.quantity ? true : undefined}
                                    aria-describedby={errors.quantity ? quantityErrorId : undefined}
                                    onChange={(event) => onChangeQuantity(event.target.value.replace(/\D/g, "").slice(0, 2))}
                                />
                                {errors.quantity && (
                                    <p id={quantityErrorId} className="error-text">
                                        {errors.quantity}
                                    </p>
                                )}
                            </div>
                        )}
                        <div className="field">
                            <label htmlFor={costId} className="label">
                                Chi phí dự kiến
                            </label>
                            <div className="relative">
                                <input id={costId} className="input num pr-8" readOnly value={price == null ? "—" : formatNumber(price)} />
                                <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-muted">
                                    ₫
                                </span>
                            </div>
                        </div>
                    </div>
                    {price != null && service.sessions.length > 0 && (
                        <div role={over > 0 ? "alert" : "status"} className={cx("alert flex-col gap-1", over > 0 ? "alert-danger" : "alert-info")}>
                            <p className="num">
                                Đã chia cho các buổi <b>{money(planned)}</b> / {money(price)}
                                {over > 0 ? (
                                    <span className="font-semibold"> · Vượt {money(over)}. Giảm chi phí của một buổi để tổng không quá giá dịch vụ.</span>
                                ) : (
                                    planned < price && <span> · Còn {money(price - planned)} chưa chia</span>
                                )}
                            </p>
                            {template.length > 0 && (
                                <p className="num text-caption">
                                    {fromTemplate
                                        ? `Điền theo template: ${open.map((session) => `${session.percent}%`).join(" / ")}`
                                        : "Đã chỉnh so với template của dịch vụ"}
                                </p>
                            )}
                        </div>
                    )}
                    {onRefill && !fromTemplate && (
                        <button type="button" className="btn btn-secondary self-end" onClick={onRefill}>
                            <RotateCcw className="size-4" aria-hidden="true" />
                            Điền lại theo template
                        </button>
                    )}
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
                                costOver={over > 0 && session.costEdited}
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
