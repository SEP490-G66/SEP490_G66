import { useId, useState } from "react";
import { ScanLine, Scissors } from "lucide-react";
import Modal from "@/components/ui/Modal";
import { cx } from "@/utils/cx";

const NOTE_MAX = 300;

const REFER_ROOM = { IMAGING: "imaging", SURGERY: "surgery" };

const ROOMS = [
    {
        value: REFER_ROOM.IMAGING,
        icon: ScanLine,
        title: "Phòng chụp chiếu",
        text: "Lượt khám tạm dừng, bệnh nhân sang hàng chờ chụp và tạm ẩn khỏi hàng chờ của bạn; quay lại hàng chờ khi kỹ thuật viên gửi kết quả.",
    },
    {
        value: REFER_ROOM.SURGERY,
        icon: Scissors,
        title: "Kết thúc khám & chuyển tiểu phẫu",
        text: "Lượt khám kết thúc tại đây như “Kết thúc lượt khám” (đơn thuốc được chốt), bệnh nhân sang hàng chờ phòng tiểu phẫu. Bệnh nhân thanh toán một lần sau khi tiểu phẫu xong.",
    },
];

// "Chỉ định chuyển phòng" (Figma). Chụp chiếu goes on to the X-ray order (onImaging); tiểu phẫu ends the examination and
// sends the patient to the minor surgery room's queue with { note } (onSurgery).
const ReferRoomDialog = ({ patientName, busy = false, onImaging, onSurgery, onClose }) => {
    const noteId = useId();
    const [room, setRoom] = useState(REFER_ROOM.IMAGING);
    const [note, setNote] = useState("");
    const wantsSurgery = room === REFER_ROOM.SURGERY;

    const submit = (event) => {
        event.preventDefault();
        if (wantsSurgery) onSurgery({ note });
        else onImaging();
    };

    return (
        <Modal title="Chỉ định chuyển phòng" description={patientName} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={submit} className="mt-5 flex flex-col gap-4">
                <fieldset className="flex flex-col gap-2.5">
                    <legend className="label mb-1">Chuyển sang</legend>
                    {ROOMS.map((option) => {
                        const Icon = option.icon;
                        const selected = room === option.value;
                        return (
                            <label
                                key={option.value}
                                className={cx(
                                    "flex cursor-pointer items-start gap-3 rounded-lg border px-3.5 py-3 transition-colors",
                                    selected ? "border-primary bg-primary-soft" : "border-border hover:border-primary",
                                )}
                            >
                                <input type="radio" name="refer-room" className="mt-1 size-4 accent-primary" checked={selected} onChange={() => setRoom(option.value)} />
                                <Icon className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
                                <span className="min-w-0">
                                    <span className="block font-semibold text-ink">{option.title}</span>
                                    <span className="block text-caption text-muted">{option.text}</span>
                                </span>
                            </label>
                        );
                    })}
                </fieldset>

                {wantsSurgery && (
                    <div className="field">
                        <label htmlFor={noteId} className="label">
                            Ghi chú cho phòng tiểu phẫu
                        </label>
                        <textarea
                            id={noteId}
                            rows={2}
                            maxLength={NOTE_MAX}
                            className="input h-auto min-h-16 py-2"
                            placeholder="Ví dụ: Nhổ răng 38 mọc lệch theo kế hoạch"
                            value={note}
                            onChange={(event) => setNote(event.target.value)}
                        />
                    </div>
                )}

                <div className="modal-actions">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={busy}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        {wantsSurgery ? "Kết thúc & chuyển tiểu phẫu" : "Tiếp tục · chỉ định chụp"}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default ReferRoomDialog;
