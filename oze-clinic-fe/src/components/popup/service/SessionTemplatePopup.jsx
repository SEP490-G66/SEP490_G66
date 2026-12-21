import { useId, useState } from "react";
import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react";
import Modal from "@/components/ui/Modal";
import { saveSessionTemplate } from "@/services/serviceManagementService";
import { SESSION_TEMPLATE_LIMITS, splitByPercent } from "@/utils/examination";
import { formatNumber } from "@/utils/format";

const lastPercent = (sessions) => 100 - sessions.slice(0, -1).reduce((total, session) => total + (Number(session.percent) || 0), 0);

// The last session collects what is left, so its percent is never typed
const withRemainder = (sessions) => (sessions.length ? sessions.map((session, index) => (index === sessions.length - 1 ? { ...session, percent: lastPercent(sessions) } : session)) : sessions);

let nextKey = 0;
const keyed = (session) => ({ ...session, key: `tpl-${nextKey++}` });

// Errors before saving: { rows: { [key]: { content?, percent? } }, total? }
const validate = (sessions) => {
    const rows = {};
    sessions.forEach((session, index) => {
        const row = {};
        const content = session.content.trim();
        if (!content) row.content = "Nhập nội dung buổi.";
        else if (content.length > SESSION_TEMPLATE_LIMITS.content) row.content = `Tối đa ${SESSION_TEMPLATE_LIMITS.content} ký tự.`;
        if (index < sessions.length - 1 && (session.percent === "" || session.percent < 0 || session.percent > 100)) row.percent = "Nhập từ 0 đến 100.";
        if (Object.keys(row).length) rows[session.key] = row;
    });
    const total = sessions.length && lastPercent(sessions) < 0 ? "Các buổi trước buổi cuối đang vượt 100%." : null;
    return { rows, total, count: Object.keys(rows).length + (total ? 1 : 0) };
};

// "Template buổi điều trị" of a service: the sessions filled in when the doctor plans it, each with what is done and the
// share of the service's cost collected then (e.g. braces: 30% deposit, 30%, the rest). The doctor can still change the
// sessions of a plan; plans already made keep theirs. Saving no session removes the template.
// service: from getServices (sessionTemplate, price = the cheapest active type's price, for the example).
const SessionTemplatePopup = ({ service, onClose, onSaved }) => {
    const [sessions, setSessions] = useState(() => withRemainder(service.sessionTemplate.map(keyed)));
    const [submitted, setSubmitted] = useState(false);
    const [saving, setSaving] = useState(false);
    const [error, setError] = useState(null);
    const baseId = useId();

    const errors = validate(sessions);
    const shown = submitted ? errors : { rows: {}, total: errors.total, count: 0 };
    const last = sessions.length - 1;
    const percents = sessions.map((session) => Number(session.percent) || 0);
    const example = service.price > 0 && !errors.total ? splitByPercent(service.price, percents) : [];

    const update = (next) => setSessions(withRemainder(next));
    const change = (key, changes) => update(sessions.map((session) => (session.key === key ? { ...session, ...changes } : session)));
    const move = (index, offset) => {
        const next = [...sessions];
        [next[index], next[index + offset]] = [next[index + offset], next[index]];
        // The session that becomes last takes what is left (withRemainder); the one moved up keeps its share as typed
        update(next);
    };
    // A new session goes before the last one, which keeps collecting the rest
    const add = () => update(sessions.length ? [...sessions.slice(0, -1), keyed({ content: "", percent: 0 }), sessions[last]] : [keyed({ content: "", percent: 100 })]);
    const remove = (key) => update(sessions.filter((session) => session.key !== key));

    const handleSave = async () => {
        setSubmitted(true);
        if (errors.count) return;
        setSaving(true);
        setError(null);
        const response = await saveSessionTemplate(service.id, sessions.map((session) => ({ content: session.content, percent: Number(session.percent) || 0 })));
        setSaving(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        onSaved(sessions.length ? response.message : "Đã bỏ các bước điều trị.");
    };

    return (
        <Modal title="Các bước điều trị" description={`${service.code} · ${service.name}`} size="lg" onClose={onClose} closeDisabled={saving}>
            <div className="mt-6 flex flex-col gap-4">
                <p className="text-body-sm text-muted">
                    Khi bác sĩ chọn dịch vụ này trong phương án điều trị, các bước được điền sẵn nội dung và chi phí theo % dưới đây. Bước cuối thu phần còn lại.
                    Bác sĩ vẫn sửa được; phương án đã lập không đổi theo template.
                </p>
                {error && (
                    <p role="alert" className="alert alert-danger">
                        {error}
                    </p>
                )}

                {sessions.length === 0 ? (
                    <p className="rounded-[10px] border border-dashed border-border-strong px-4 py-6 text-center text-muted">
                        Dịch vụ chưa có template. Bác sĩ tự nhập các bước khi lập phương án.
                    </p>
                ) : (
                    <ol className="flex flex-col gap-3">
                        {sessions.map((session, index) => {
                            const rowErrors = shown.rows[session.key] ?? {};
                            const contentId = `${baseId}-content-${session.key}`;
                            const percentId = `${baseId}-percent-${session.key}`;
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
                                    <div className="field w-36">
                                        <label htmlFor={percentId} className="label">
                                            Thu ở buổi này
                                        </label>
                                        <div className="relative">
                                            <input
                                                id={percentId}
                                                className="input num pr-8 text-right"
                                                inputMode="numeric"
                                                readOnly={index === last}
                                                value={session.percent}
                                                aria-invalid={rowErrors.percent ? true : undefined}
                                                aria-describedby={rowErrors.percent ? `${percentId}-error` : index === last ? `${percentId}-hint` : undefined}
                                                onChange={(event) => {
                                                    const digits = event.target.value.replace(/\D/g, "").slice(0, 3);
                                                    change(session.key, { percent: digits === "" ? "" : Number(digits) });
                                                }}
                                            />
                                            <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-muted">
                                                %
                                            </span>
                                        </div>
                                        {rowErrors.percent ? (
                                            <p id={`${percentId}-error`} className="error-text">
                                                {rowErrors.percent}
                                            </p>
                                        ) : (
                                            index === last && (
                                                <p id={`${percentId}-hint`} className="text-caption text-muted">
                                                    Phần còn lại
                                                </p>
                                            )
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

                {sessions.length > 0 && (
                    <div role={errors.total ? "alert" : "status"} className={errors.total ? "alert alert-danger" : "alert alert-info"}>
                        {errors.total ? (
                            <p>{errors.total} Giảm % để buổi cuối còn phần thanh toán.</p>
                        ) : (
                            <p className="num">
                                {percents.map((percent, index) => `Buổi ${index + 1}: ${percent}%`).join(" · ")}
                                {example.length > 0 && (
                                    <span className="block text-caption">
                                        Ví dụ với giá {formatNumber(service.price)} ₫: {example.map((amount) => `${formatNumber(amount)} ₫`).join(" + ")}
                                    </span>
                                )}
                            </p>
                        )}
                    </div>
                )}

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="button" className="btn btn-primary" disabled={saving} onClick={handleSave}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        Lưu template
                    </button>
                </div>
            </div>
        </Modal>
    );
};

export default SessionTemplatePopup;
