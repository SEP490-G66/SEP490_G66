import { procedureAmount } from "@/utils/examination";
import { formatNumber } from "@/utils/format";
import ConfirmExamDialog from "./ConfirmExamDialog";

// "Xoá thủ thuật?": names the procedure and its amount, which leaves the session's actual cost.
const TreatmentItemDeleteDialog = ({ item, busy = false, onConfirm, onClose }) => (
    <ConfirmExamDialog
        title="Xoá thủ thuật?"
        description={`${item.name.replace(/[.\s]+$/, "")} · ${formatNumber(procedureAmount(item))} ₫ sẽ bị xoá khỏi chi phí thực tế của buổi này.`}
        confirmLabel="Xoá thủ thuật"
        danger
        busy={busy}
        onConfirm={onConfirm}
        onClose={onClose}
    />
);

export default TreatmentItemDeleteDialog;
