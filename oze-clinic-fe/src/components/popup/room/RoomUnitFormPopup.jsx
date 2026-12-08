import { useState } from "react";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";
import Toggle from "@/components/ui/Toggle";
import { createRoomUnit, updateRoomUnit } from "@/services/roomService";
import { ROOM_STATUSES, roomUnitNoun } from "@/utils/constants/room";
import { isRequiredEmpty, requiredMessage } from "@/utils/validation";

const UNIT_LIMITS = { CODE_MAX: 30, NAME_MAX: 100, NOTE_MAX: 500 };

const EMPTY_FORM = { code: "", name: "", status: ROOM_STATUSES.ACTIVE, note: "" };

const normalizeUnitStatus = (status) => (status === ROOM_STATUSES.ACTIVE ? ROOM_STATUSES.ACTIVE : ROOM_STATUSES.INACTIVE);

const validateUnit = (form, editing) => {
    const errors = {};
    if (!editing) {
        if (isRequiredEmpty(form.code)) errors.code = requiredMessage("mã");
        else if (form.code.trim().length > UNIT_LIMITS.CODE_MAX) errors.code = `Mã không được vượt quá ${UNIT_LIMITS.CODE_MAX} ký tự.`;
    }
    if (isRequiredEmpty(form.name)) errors.name = requiredMessage("tên");
    else if (form.name.trim().length > UNIT_LIMITS.NAME_MAX) errors.name = `Tên không được vượt quá ${UNIT_LIMITS.NAME_MAX} ký tự.`;
    if (editing && !form.status) errors.status = "Vui lòng chọn trạng thái.";
    return errors;
};

const toUnitForm = (unit) => ({
    code: unit.code,
    name: unit.name,
    status: normalizeUnitStatus(unit.status),
    note: unit.note ?? "",
});

// Add or edit a chair/machine of a room. Status is Active/Inactive via toggle; locked while in use.
const RoomUnitFormPopup = ({ room, unit, onClose, onSaved }) => {
    const editing = Boolean(unit);
    const noun = roomUnitNoun(room.type);
    const lockOff = editing && unit.inUse;
    const [form, setForm] = useState(() => (editing ? toUnitForm(unit) : EMPTY_FORM));
    const [errors, setErrors] = useState({});
    const [saving, setSaving] = useState(false);

    const fieldProps = (name, { disabled = false } = {}) => ({
        id: `room-unit-${name}`,
        name,
        value: form[name],
        disabled,
        "aria-invalid": Boolean(errors[name]),
        "aria-describedby": errors[name] ? `room-unit-${name}-error` : undefined,
        onChange: (event) => {
            setForm((current) => ({ ...current, [name]: event.target.value }));
            setErrors((current) => ({ ...current, [name]: undefined, form: undefined }));
        },
    });

    const handleSubmit = async (event) => {
        event.preventDefault();
        const nextErrors = validateUnit(form, editing);
        setErrors(nextErrors);
        if (Object.keys(nextErrors).length > 0) {
            event.currentTarget.querySelector('[aria-invalid="true"]')?.focus();
            return;
        }

        if (editing && unit.inUse && form.status !== ROOM_STATUSES.ACTIVE) {
            setErrors({
                form: `${noun.charAt(0).toUpperCase()}${noun.slice(1)} đang được sử dụng. Hãy kết thúc ca hiện tại trước khi ngừng sử dụng.`,
            });
            return;
        }

        setSaving(true);
        const result = editing
            ? await updateRoomUnit(room.id, unit.id, form, { noun })
            : await createRoomUnit(room.id, form, { noun });
        setSaving(false);

        if (!result.success) {
            setErrors(result.errors ?? {});
            return;
        }
        onSaved(result.message);
    };

    const active = form.status === ROOM_STATUSES.ACTIVE;

    return (
        <Modal
            title={editing ? `Chỉnh sửa ${noun}` : `Thêm ${noun}`}
            description={room.name}
            onClose={onClose}
            closeDisabled={saving}
        >
            <form noValidate onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
                {errors.form && (
                    <p role="alert" className="alert alert-danger">
                        {errors.form}
                    </p>
                )}
                <div className="grid gap-4 sm:grid-cols-2">
                    <FormField
                        id="room-unit-code"
                        label={`Mã ${noun}`}
                        required
                        error={errors.code}
                        help={editing ? undefined : "Duy nhất trong cả phòng khám."}
                    >
                        <input
                            {...fieldProps("code", { disabled: editing })}
                            className="input"
                            placeholder={room.type === "XRay" ? "Ví dụ: X01-M1" : "Ví dụ: P101-G1"}
                            maxLength={UNIT_LIMITS.CODE_MAX}
                        />
                    </FormField>
                    <FormField id="room-unit-name" label={`Tên ${noun}`} required error={errors.name}>
                        <input
                            {...fieldProps("name")}
                            className="input"
                            placeholder={room.type === "XRay" ? "Ví dụ: Máy X-quang toàn cảnh" : "Ví dụ: Ghế 1"}
                            maxLength={UNIT_LIMITS.NAME_MAX}
                        />
                    </FormField>
                </div>
                {editing && (
                    <FormField
                        id="room-unit-status"
                        label="Trạng thái"
                        required
                        error={errors.status}
                        help={
                            lockOff
                                ? `${noun.charAt(0).toUpperCase()}${noun.slice(1)} đang được sử dụng, không thể ngừng sử dụng.`
                                : undefined
                        }
                    >
                        <div className="flex h-11 items-center gap-3">
                            <Toggle
                                key={`room-unit-status-${form.status}`}
                                checked={active}
                                disabled={lockOff || saving}
                                label={active ? "Chuyển sang Ngừng sử dụng" : "Chuyển sang Hoạt động"}
                                onChange={(next) => {
                                    setForm((current) => ({
                                        ...current,
                                        status: next ? ROOM_STATUSES.ACTIVE : ROOM_STATUSES.INACTIVE,
                                    }));
                                    setErrors((current) => ({ ...current, status: undefined, form: undefined }));
                                    return true;
                                }}
                            />
                            <span className="text-label text-ink">{active ? "Hoạt động" : "Ngừng sử dụng"}</span>
                        </div>
                    </FormField>
                )}
                <FormField id="room-unit-note" label="Ghi chú" error={errors.note}>
                    <textarea {...fieldProps("note")} className="input" rows={3} maxLength={UNIT_LIMITS.NOTE_MAX} />
                </FormField>
                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={saving}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        {`Lưu ${noun}`}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default RoomUnitFormPopup;
