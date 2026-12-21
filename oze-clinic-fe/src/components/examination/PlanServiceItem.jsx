import { useEffect, useId, useState } from "react";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, RotateCcw, Trash2 } from "lucide-react";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { sessionsCost, sessionsOverPrice, sessionsUnderPrice } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import { PLAN_SERVICE_STATUS } from "@/utils/messages";
import PlanSessionForm from "./PlanSessionForm";
import PlanTypePicker from "./PlanTypePicker";

const money = (amount) => (amount == null ? "—" : `${formatNumber(amount)} ₫`);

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

const isFixed = (session) => session.status === "done" || Boolean(session.lockReason);

// One service of the plan, in treatment order. Header: the type's name as the title ("Điều trị tủy răng"), the service
// under it ("Nha khoa tổng quát"), then "2 buổi · 1.500.000 ₫" and the status.
// Expanded: "Loại dịch vụ" (only while no type is chosen; the type is picked when the service is added), its sessions and
// "+ Thêm buổi điều trị". The cost (the type's price × the quantity) is shown in the header.
// price: the service's cost from the price list (null = not known / no type yet); groupName: the service's own name.
// errors: { service?, type?, quantity?: message, sessions: { [sessionId]: {...} } } from validatePlan.
// template: the service's treatment template [{ content, percent }]; onRefill: fills the sessions in again from it (not
// given once a session is done or started, or when the service has no template).
// onRemove: takes the service out of the plan (not given once a session is done or started).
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
    onAddSession,
    onChangeSession,
    onMoveSession,
    onRemoveSession,
}) => {
    const panelId = useId();
    const typeId = useId();
    const typeErrorId = useId();
    const ToggleIcon = expanded ? ChevronDown : ChevronRight;
    const hasErrors = Boolean(errors.service) || Boolean(errors.type) || Boolean(errors.quantity) || Object.keys(errors.sessions ?? {}).length > 0;
    const type = typeOptions.find((option) => option.id === service.typeId);
    const title = type?.name ?? groupName;
    const subtitle = typeOptions.length ? (type ? groupName : "Chưa chọn loại dịch vụ") : null;
    // The sessions' costs together, against the service's price: a warning as soon as they go over it
    const planned = sessionsCost(service.sessions);
    // An agreed service: what the patient paid for its sessions against its price
    const billed = service.agreedPrice != null || service.sessions.some((session) => session.payment);
    const paid = service.sessions.reduce((total, session) => total + (session.amountPaid || 0), 0);
    const toPay = price ?? planned;
    const paidPercent = toPay > 0 ? Math.min(100, Math.round((paid / toPay) * 100)) : 0;
    const over = sessionsOverPrice(service, price);
    const under = sessionsUnderPrice(service, price);
    // Every open session still has the template's share: the sessions are as the template fills them in
    const open = service.sessions.filter((session) => !isFixed(session));
    // Money of the service not collected by the sessions done, being done or invoiced: the last session not done carries it,
    // so it cannot be removed (the doctor gets a warning instead)
    const fixed = service.sessions.filter(isFixed);
    const unpaid = price == null || !(fixed.length || service.startedBefore) ? 0 : Math.max(0, price - sessionsCost(fixed));
    const lastCarriesUnpaid = unpaid > 0 && open.length === 1;
    const [blockedId, setBlockedId] = useState(null);
    const blocked = lastCarriesUnpaid && open[0].id === blockedId;
    // The warning goes away by itself after 2 seconds
    useEffect(() => {
        if (blockedId == null) return undefined;
        const timer = setTimeout(() => setBlockedId(null), 2000);
        return () => clearTimeout(timer);
    }, [blockedId]);
    const fromTemplate = template.length > 0 && open.length > 0 && open.every((session) => session.percent != null && !session.costEdited);

    return (
        <li className={cx("overflow-hidden rounded-[10px] border", expanded ? "border-primary" : hasErrors ? "border-danger" : "border-border")}>
            <div className={cx("px-4 py-3", expanded && "border-b border-primary/30 bg-primary-softer")}>
                <div className="flex items-center gap-3">
                    <span className="num grid size-7 shrink-0 place-items-center rounded-full bg-primary text-caption font-semibold text-on-primary">
                        {index + 1}
                    </span>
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
                {/* An agreed service: what the patient paid against its price, as a bar under the header */}
                {billed && (
                    <div className="mt-3 flex items-center gap-3 border-t border-border pt-3 pl-10">
                        <span className="h-2 min-w-0 flex-1 overflow-hidden rounded-full bg-border" aria-hidden="true">
                            <span className="block h-full rounded-full bg-success" style={{ width: `${paidPercent}%` }} />
                        </span>
                        <span
                            className="num shrink-0 text-caption whitespace-nowrap"
                            aria-label={`Đã thanh toán ${money(paid)} trên ${money(toPay)}`}
                        >
                            <span className="text-muted">Đã thanh toán </span>
                            <b className={paid >= toPay && toPay > 0 ? "text-success" : "text-ink"}>{money(paid)}</b>
                            <span className="text-muted"> / {money(toPay)}</span>
                        </span>
                    </div>
                )}
            </div>

            {expanded && (
                <div id={panelId} className="flex flex-col gap-3 p-4">
                    {/* Only while no type is chosen (a plan made before the service had types): the type is picked when the service is added */}
                    {typeOptions.length > 0 && !type && (
                        <div className="field">
                            <label htmlFor={typeId} className="label">
                                Loại dịch vụ
                                <span className="text-danger-solid"> *</span>
                            </label>
                            <PlanTypePicker
                                id={typeId}
                                options={typeOptions}
                                value={service.typeId ?? ""}
                                invalid={Boolean(errors.type)}
                                describedBy={errors.type ? typeErrorId : undefined}
                                onChange={onChangeType}
                            />
                            {errors.type && (
                                <p id={typeErrorId} className="error-text">
                                    {errors.type}
                                </p>
                            )}
                        </div>
                    )}
                    {/* However many sessions there are, they must cost the service's price: over or under it is an error */}
                    {/* One row: the sessions' total against the service's price when it does not match (an error), and "Điền lại" */}
                    {((price != null && (over > 0 || under > 0)) || (onRefill && !fromTemplate)) && (
                        <div className="flex items-center gap-3">
                            {price != null && (over > 0 || under > 0) && (
                                <p role="alert" className="num min-w-0 flex-1 text-body-sm text-danger">
                                    Tổng các buổi {money(planned)} / {money(price)} ·{" "}
                                    <b>{over > 0 ? `vượt ${money(over)}` : `còn thiếu ${money(under)}`}</b>
                                </p>
                            )}
                            {onRefill && !fromTemplate && (
                                <button type="button" className="btn btn-secondary ml-auto shrink-0" onClick={onRefill}>
                                    <RotateCcw className="size-4" aria-hidden="true" />
                                    Điền lại
                                </button>
                            )}
                        </div>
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
                                onRemove={() => (lastCarriesUnpaid && !isFixed(session) ? setBlockedId(session.id) : onRemoveSession(session.id))}
                                notice={blocked && session.id === blockedId ? `Còn ${money(unpaid)} chưa thu nên không xóa được buổi cuối.` : ""}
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
