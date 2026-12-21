import { useId } from "react";
import { ArrowDown, ArrowUp } from "lucide-react";
import SessionPaymentBadge from "@/components/examination/SessionPaymentBadge";
import StatusBadge from "@/components/ui/StatusBadge";
import { formatNumber } from "@/utils/format";
import { PLAN_SESSION_STATUS } from "@/utils/messages";
import RowActions from "./RowActions";

const Required = () => <span className="text-danger-solid"> *</span>;

const FieldError = ({ id, message }) =>
    message ? (
        <p id={id} className="error-text">
            {message}
        </p>
    ) : null;

const MoveButton = ({ icon: Icon, label, onClick }) => (
    <button
        type="button"
        className="inline-grid size-8 shrink-0 cursor-pointer place-items-center rounded-md text-muted outline-none hover:bg-primary-soft hover:text-primary focus-visible:shadow-focus disabled:cursor-not-allowed disabled:opacity-40"
        aria-label={label}
        title={label}
        disabled={!onClick}
        onClick={onClick}
    >
        <Icon className="size-4" aria-hidden="true" />
    </button>
);

// One treatment session of a planned service ("Buổi 1"): "Nội dung" (what is done), the planned date, its cost and the clinical
// note, all shown so they are quick to fill in. The cost is planned for the whole service (PlanServiceItem) and shared by its
// sessions; the doctor may change a session's share (the others then share what is left), but the sessions together may not
// cost more than the service. The share is what the session is billed by once done. The planned date is only part of the
// plan: the front desk books the appointment later.
// session: see utils/examination (newPlanSession). errors: { title?, date? } from validatePlan. costOver: the service's
// sessions cost more than its price (this session's cost was typed), the cost box is marked.
// onChange receives the changed fields; onMoveUp / onMoveDown are missing when the session cannot move that way.
// notice: a short message under the session's header (why it was not removed), shown for a moment
const PlanSessionForm = ({ index, session, errors = {}, costOver = false, notice = "", onChange, onMoveUp, onMoveDown, onRemove }) => {
    const ids = {
        title: useId(),
        date: useId(),
        cost: useId(),
        note: useId(),
        titleError: useId(),
        dateError: useId(),
    };
    const locked = Boolean(session.lockReason);

    return (
        <fieldset disabled={locked || undefined} className="flex flex-col gap-3 rounded-[10px] border border-border p-4 disabled:bg-surface-tint">
            <legend className="sr-only">Buổi {index + 1}</legend>
            <div className="flex flex-wrap items-center gap-2">
                <span className="num rounded-full bg-primary-soft px-2 py-0.5 text-caption font-semibold text-primary">Buổi {index + 1}</span>
                {session.lockReason && session.status !== "done" ? (
                    <span className="badge badge-info">{session.lockReason} · không sửa</span>
                ) : (
                    <StatusBadge status={session.status} labels={PLAN_SESSION_STATUS} />
                )}
                <SessionPaymentBadge session={session} />
                {!locked && (
                    <span className="ml-auto inline-flex items-center gap-1">
                        <MoveButton icon={ArrowUp} label={`Đưa buổi ${index + 1} lên trước`} onClick={onMoveUp} />
                        <MoveButton icon={ArrowDown} label={`Đưa buổi ${index + 1} xuống sau`} onClick={onMoveDown} />
                        {onRemove && <RowActions label={`buổi ${index + 1}`} onRemove={onRemove} />}
                    </span>
                )}
            </div>
            {notice && (
                <p role="alert" className="num -mt-1 text-right text-caption text-danger">
                    {notice}
                </p>
            )}

            <div className="field">
                <label htmlFor={ids.title} className="label">
                    Nội dung
                    <Required />
                </label>
                <input maxLength={200}
                    id={ids.title}
                    className="input"
                    placeholder="Ví dụ: Lấy cao răng hai hàm"
                    value={session.title}
                    aria-invalid={errors.title ? true : undefined}
                    aria-describedby={errors.title ? ids.titleError : undefined}
                    onChange={(event) => onChange({ title: event.target.value })}
                />
                <FieldError id={ids.titleError} message={errors.title} />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="field">
                    <label htmlFor={ids.date} className="label">
                        Ngày dự kiến
                    </label>
                    <input
                        id={ids.date}
                        type="date"
                        className="input"
                        value={session.date}
                        aria-invalid={errors.date ? true : undefined}
                        aria-describedby={errors.date ? ids.dateError : undefined}
                        onChange={(event) => onChange({ date: event.target.value })}
                    />
                    <FieldError id={ids.dateError} message={errors.date} />
                </div>
                <div className="field">
                    <label htmlFor={ids.cost} className="label">
                        Chi phí buổi
                    </label>
                    <div className="relative">
                        <input
                            id={ids.cost}
                            className="input num pr-8 text-right"
                            inputMode="numeric"
                            value={Number.isFinite(session.cost) ? formatNumber(session.cost) : ""}
                            aria-invalid={costOver ? true : undefined}
                            onChange={(event) => {
                                const digits = event.target.value.replace(/\D/g, "").slice(0, 10);
                                onChange({ cost: digits ? Number(digits) : 0, costEdited: true });
                            }}
                        />
                        <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-muted">
                            ₫
                        </span>
                    </div>
                </div>
            </div>
            <div className="field">
                <label htmlFor={ids.note} className="label">
                    Ghi chú chuyên môn
                </label>
                <textarea maxLength={2000}
                    id={ids.note}
                    className="input"
                    placeholder="Ví dụ: Đặt thuốc tạm Ca(OH)₂, hẹn kiểm tra triệu chứng buổi sau"
                    value={session.note}
                    onChange={(event) => onChange({ note: event.target.value })}
                />
            </div>
        </fieldset>
    );
};

export default PlanSessionForm;
