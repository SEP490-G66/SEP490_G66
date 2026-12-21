import { useId, useState } from "react";
import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react";
import Modal from "@/components/ui/Modal";
import { SESSION_TEMPLATE_LIMITS } from "@/utils/examination";
import { formatNumber } from "@/utils/format";

const lastAmount = (sessions, price) => price - sessions.slice(0, -1).reduce((total, session) => total + (Number(session.amount) || 0), 0);

let nextKey = 0;
const keyed = (session) => ({ ...session, key: `tpl-${nextKey++}` });

// Errors before saving: { rows: { [key]: { content? } }, total? }
const validate = (sessions, price) => {
    const rows = {};
    sessions.forEach((session) => {
        const row = {};
        const content = session.content.trim();
        if (!content) row.content = "Nhập nội dung buổi.";
        else if (content.length > SESSION_TEMPLATE_LIMITS.content) row.content = `Tối đa ${SESSION_TEMPLATE_LIMITS.content} ký tự.`;
        if (Object.keys(row).length) rows[session.key] = row;
    });
    const total = sessions.length && lastAmount(sessions, price) < 0 ? `Các buổi trước buổi cuối đang vượt giá ${formatNumber(price)} ₫.` : null;
    return { rows, total, count: Object.keys(rows).length + (total ? 1 : 0) };
};

// "Các bước điều trị" of a service without types, or of one type: the sessions filled in when the doctor plans it, each
// with what is done and the amount collected then; the last session collects what is left of the price. The doctor can
// still change the sessions of a plan; plans already made keep theirs. Saving no session removes the template.
// item: { code, name, price, sessionTemplate: [{ content, amount }] }; save(sessions) -> response.
const SessionTemplatePopup = ({ item, save, onClose, onSaved }) => {
    const price = Number(item.price) || 0;
    const [sessions, setSessions] = useState(() => item.sessionTemplate.map(keyed));
    const [submitted, setSubmitted] = useState(false);
    const [saving, setSaving] = useState(false);
    const [error, setError] = useState(null);
    const baseId = useId();

    const errors = validate(sessions, price);
    const shown = submitted ? errors : { rows: {}, total: errors.total, count: 0 };
    const last = sessions.length - 1;
    // The amounts as they are saved: the last session takes what is left
    const amounts = sessions.map((session, index) => (index === last ? lastAmount(sessions, price) : Number(session.amount) || 0));

    const update = setSessions;
    const change = (key, changes) => update(sessions.map((session) => (session.key === key ? { ...session, ...changes } : session)));
    const move = (index, offset) => {
        const next = [...sessions];
        [next[index], next[index + offset]] = [next[index + offset], next[index]];
        // The session that becomes last takes what is left; the one moved up keeps its amount as typed
        update(next);
    };
    // A new session goes before the last one, which keeps collecting the rest
    const add = () => update(sessions.length ? [...sessions.slice(0, -1), keyed({ content: "", amount: 0 }), sessions[last]] : [keyed({ content: "", amount: 0 })]);
    const remove = (key) => update(sessions.filter((session) => session.key !== key));

    const handleSave = async () => {
        setSubmitted(true);
        if (errors.count) return;
        setSaving(true);
        setError(null);
        const response = await save(sessions.map((session, index) => ({ content: session.content, amount: amounts[index] })));
        setSaving(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        onSaved(sessions.length ? response.message : "Đã bỏ các bước điều trị.");
    };

    return (
        <Modal title="Các bước điều trị" description={`${item.code} · ${item.name} · ${formatNumber(price)} ₫`} size="lg" onClose={onClose} closeDisabled={saving}>
            <div className="mt-6 flex flex-col gap-4">
                {error && (
                    <p role="alert" className="alert alert-danger">
                        {error}
                    </p>
                )}

                {sessions.length === 0 ? (
                    <p className="rounded-[10px] border border-dashed border-border-strong px-4 py-6 text-center text-muted">
                        Chưa có bước điều trị.
                    </p>
                ) : (
                    <ol className="flex flex-col gap-3">
                        {sessions.map((session, index) => {
                            const rowErrors = shown.rows[session.key] ?? {};
                            const contentId = `${baseId}-content-${session.key}`;
                            const amountId = `${baseId}-amount-${session.key}`;
                            return (
                                <li key={session.key} className="flex flex-wrap items-start gap-3 rounded-[10px] border border-border p-3">
                                    <span className="num mt-8 shrink-0 rounded-full bg-primary-soft px-2.5 py-0.5 text-caption font-semibold text-primary">Bước {index + 1}</span>
                                    <div className="field min-w-56 flex-1">
                                        <label htmlFor={contentId} className="label">
                                            Nội dung
                                            <span className="text-danger-solid"> *</span>
                                        </label>
                                        <input
                                            id={contentId}
                                            className="input"
                                            maxLength={SESSION_TEMPLATE_LIMITS.content}
                                            value={session.content}
                                            placeholder="Ví dụ: Lấy dấu hàm và gắn mắc cài"
                                            aria-invalid={rowErrors.content ? true : undefined}
                                            aria-describedby={rowErrors.content ? `${contentId}-error` : undefined}
                                            onChange={(event) => change(session.key, { content: event.target.value })}
                                        />
                                        {rowErrors.content && (
                                            <p id={`${contentId}-error`} className="error-text">
                                                {rowErrors.content}
                                            </p>
                                        )}
                                    </div>
                                    <div className="field w-44">
                                        <label htmlFor={amountId} className="label">
                                            Thu ở buổi này
                                        </label>
                                        <div className="relative">
                                            <input
                                                id={amountId}
                                                className="input num pr-8 text-right"
                                                inputMode="numeric"
                                                readOnly={index === last}
                                                value={formatNumber(amounts[index])}
                                                aria-describedby={index === last ? `${amountId}-hint` : undefined}
                                                onChange={(event) => {
                                                    const digits = event.target.value.replace(/\D/g, "").slice(0, 12);
                                                    change(session.key, { amount: digits === "" ? 0 : Number(digits) });
                                                }}
                                            />
                                            <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-muted">
                                                ₫
                                            </span>
                                        </div>
                                        {index === last && (
                                            <p id={`${amountId}-hint`} className="text-caption text-muted">
                                                Phần còn lại
                                            </p>
                                        )}
                                    </div>
                                    <div className="mt-7 flex shrink-0 gap-1">
                                        <button type="button" className="btn btn-secondary btn-icon size-9" aria-label={`Đưa buổi ${index + 1} lên trước`} disabled={index === 0} onClick={() => move(index, -1)}>
                                            <ArrowUp className="size-4" aria-hidden="true" />
                                        </button>
                                        <button type="button" className="btn btn-secondary btn-icon size-9" aria-label={`Đưa buổi ${index + 1} xuống sau`} disabled={index === last} onClick={() => move(index, 1)}>
                                            <ArrowDown className="size-4" aria-hidden="true" />
                                        </button>
                                        <button type="button" className="btn btn-secondary btn-icon size-9" aria-label={`Xoá buổi ${index + 1}`} onClick={() => remove(session.key)}>
                                            <Trash2 className="size-4" aria-hidden="true" />
                                        </button>
                                    </div>
                                </li>
                            );
                        })}
                    </ol>
                )}

                {sessions.length < SESSION_TEMPLATE_LIMITS.sessions && (
                    <button
                        type="button"
                        className="flex h-11 cursor-pointer items-center justify-center gap-2 rounded-[10px] border border-dashed border-primary text-body-sm font-medium text-primary outline-none hover:bg-primary-softer focus-visible:shadow-focus"
                        onClick={add}
                    >
                        <Plus className="size-4" aria-hidden="true" />
                        Thêm buổi
                    </button>
                )}

                {errors.total && (
                    <p role="alert" className="alert alert-danger">
                        {errors.total}
                    </p>
                )}

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="button" className="btn btn-primary" disabled={saving} onClick={handleSave}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        Lưu
                    </button>
                </div>
            </div>
        </Modal>
    );
};

export default SessionTemplatePopup;
