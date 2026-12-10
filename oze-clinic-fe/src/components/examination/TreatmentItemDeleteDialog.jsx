import ConfirmExamDialog from "./ConfirmExamDialog";

// "Xoá thủ thuật?": names the procedure that leaves the session's record.
const TreatmentItemDeleteDialog = ({ item, busy = false, onConfirm, onClose }) => (
    <ConfirmExamDialog
        title="Xoá thủ thuật?"
        description={`${item.name.replace(/[.\s]+$/, "")} sẽ bị xoá khỏi buổi điều trị này.`}
        confirmLabel="Xoá thủ thuật"
        danger
        busy={busy}
        onConfirm={onConfirm}
        onClose={onClose}
    />
);

export default TreatmentItemDeleteDialog;
