import { useState } from "react";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";
import Toggle from "@/components/ui/Toggle";
import { createRoom, ROOM_SLOT_MAX, ROOM_SLOT_MIN, updateRoom } from "@/services/roomService";
import { cx } from "@/utils/cx";
import { ROOM_STATUSES, ROOM_TYPE_OPTIONS, normalizeRoomStatus } from "@/utils/constants/room";
import { isRequiredEmpty, requiredMessage } from "@/utils/validation";

const ROOM_LIMITS = { NAME_MAX: 100, FLOOR_MAX: 20, DESCRIPTION_MAX: 500 };

const EMPTY_FORM = {
    name: "",
    type: "",
    floor: "",
    status: ROOM_STATUSES.ACTIVE,
    description: "",
    slotCount: String(ROOM_SLOT_MIN),
};

const validateRoom = (form, editing) => {
    const errors = {};
    if (isRequiredEmpty(form.name)) errors.name = requiredMessage("tên phòng");
    else if (form.name.trim().length > ROOM_LIMITS.NAME_MAX) errors.name = `Tên phòng không được vượt quá ${ROOM_LIMITS.NAME_MAX} ký tự.`;
    if (!form.type) errors.type = "Vui lòng chọn loại phòng.";
    if (editing && !form.status) errors.status = "Vui lòng chọn trạng thái.";
    const raw = String(form.slotCount ?? "").trim();
    const count = raw === "" ? NaN : Number(raw);
    if (!Number.isInteger(count) || count < ROOM_SLOT_MIN || count > ROOM_SLOT_MAX) {
        errors.slotCount = `Số slot phải là số nguyên từ ${ROOM_SLOT_MIN} đến ${ROOM_SLOT_MAX}.`;
    }
    return errors;
};

const toRoomForm = (room) => ({
    name: room.name,
    type: room.type,
    floor: room.floor ?? "",
    status: normalizeRoomStatus(room.status),
    description: room.description ?? "",
    slotCount: String(room.slotCount ?? ROOM_SLOT_MIN),
});

// Add (room = null) or update a room. onSaved(message) runs after a successful save.
const RoomFormPopup = ({ room, onClose, onSaved }) => {
    const editing = Boolean(room);
    const [form, setForm] = useState(() => (editing ? toRoomForm(room) : EMPTY_FORM));
    const [errors, setErrors] = useState({});
    const [saving, setSaving] = useState(false);

    const fieldProps = (name) => ({
        id: `room-${name}`,
        name,
        value: form[name],
        "aria-invalid": Boolean(errors[name]),
        "aria-describedby": errors[name] ? `room-${name}-error` : undefined,
        onChange: (event) => {
            setForm((current) => ({ ...current, [name]: event.target.value }));
            setErrors((current) => ({ ...current, [name]: undefined, form: undefined }));
        },
    });

    const handleSubmit = async (event) => {
        event.preventDefault();
        const nextErrors = validateRoom(form, editing);
        setErrors(nextErrors);
        if (Object.keys(nextErrors).length > 0) {
            event.currentTarget.querySelector('[aria-invalid="true"]')?.focus();
            return;
        }

        setSaving(true);
        const payload = { ...form, slotCount: Number(String(form.slotCount).trim()) };
        const result = editing ? await updateRoom(room.id, payload) : await createRoom(payload);
        setSaving(false);

        if (!result.success) {
            setErrors(result.errors ?? {});
            return;
        }
        onSaved(result.message);
    };

    return (
        <Modal title={editing ? "Chỉnh sửa phòng" : "Thêm phòng"} onClose={onClose} closeDisabled={saving}>
            <form noValidate onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
                {errors.form && (
                    <p role="alert" className="alert alert-danger">
                        {errors.form}
                    </p>
                )}
                <FormField id="room-name" label="Tên phòng" required error={errors.name}>
                    <input {...fieldProps("name")} className="input" placeholder="Ví dụ: Phòng chụp chiếu 3" maxLength={ROOM_LIMITS.NAME_MAX} />
                </FormField>
                <div className="grid gap-4 sm:grid-cols-2">
                    <FormField id="room-type" label="Loại phòng" required error={errors.type}>
                        <select {...fieldProps("type")} className={cx("input", !form.type && "text-placeholder")}>
                            <option value="">Chọn loại phòng</option>
                            {ROOM_TYPE_OPTIONS.map((option) => (
                                <option key={option.value} value={option.value} className="text-ink">
                                    {option.label}
                                </option>
                            ))}
                        </select>
                    </FormField>
                    <FormField id="room-floor" label="Tầng">
                        <input {...fieldProps("floor")} className="input" placeholder="Ví dụ: Tầng 1" maxLength={ROOM_LIMITS.FLOOR_MAX} />
                    </FormField>
                </div>
                {/* A new room always starts active (the backend sets it), so the status is only chosen when editing */}
                {editing && (
                    <FormField id="room-status" label="Trạng thái" required error={errors.status}>
                        <div className="flex h-11 items-center gap-3">
                            <Toggle
                                key={`room-status-${form.status}`}
                                checked={form.status === ROOM_STATUSES.ACTIVE}
                                disabled={saving}
                                label={
                                    form.status === ROOM_STATUSES.ACTIVE
                                        ? "Chuyển sang Ngừng sử dụng"
                                        : "Chuyển sang Hoạt động"
                                }
                                onChange={(next) => {
                                    setForm((current) => ({
                                        ...current,
                                        status: next ? ROOM_STATUSES.ACTIVE : ROOM_STATUSES.INACTIVE,
                                    }));
                                    setErrors((current) => ({ ...current, status: undefined, form: undefined }));
                                    return true;
                                }}
                            />
                            <span className="text-label text-ink">
                                {form.status === ROOM_STATUSES.ACTIVE ? "Hoạt động" : "Ngừng sử dụng"}
                            </span>
                        </div>
                    </FormField>
                )}
                <FormField id="room-slotCount" label="Số slot" required error={errors.slotCount}>
                    <input
                        {...fieldProps("slotCount")}
                        type="number"
                        min={ROOM_SLOT_MIN}
                        max={ROOM_SLOT_MAX}
                        step={1}
                        className="input"
                    />
                </FormField>
                <FormField id="room-description" label="Mô tả">
                    <textarea {...fieldProps("description")} className="input" rows={3} maxLength={ROOM_LIMITS.DESCRIPTION_MAX} />
                </FormField>
                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={saving}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        Lưu phòng
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default RoomFormPopup;
