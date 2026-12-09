import { useState } from "react";
import { toast } from "react-toastify";
import Modal from "@/components/ui/Modal";
import { deleteDependent } from "@/services/dependentService";
import { DEPENDENT_TEXT as TEXT, GENERIC_ERROR_MESSAGE } from "@/utils/messages";

const DeleteDependentModal = ({ dependent, onClose, onDeleted }) => {
    const [deleting, setDeleting] = useState(false);
    const [formAlert, setFormAlert] = useState(null);

    const handleDelete = async () => {
        setFormAlert(null);
        setDeleting(true);
        const result = await deleteDependent(dependent.id);
        setDeleting(false);
        if (!result.success) {
            setFormAlert(result.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(result.message);
        onDeleted(dependent.id);
    };

    return (
        <Modal title={TEXT.DELETE_TITLE} description={TEXT.DELETE_CONFIRM(dependent.fullName)} onClose={onClose} closeDisabled={deleting}>
            <div className="mt-6 flex flex-col gap-4">
                {formAlert && (
                    <div role="alert" className="alert alert-danger">
                        {formAlert}
                    </div>
                )}
                <div className="modal-actions">
                    <button type="button" className="btn btn-secondary" disabled={deleting} onClick={onClose}>
                        {TEXT.CANCEL}
                    </button>
                    <button type="button" className="btn btn-danger" disabled={deleting} onClick={handleDelete}>
                        {deleting && <span className="btn-spinner" aria-hidden="true" />}
                        {deleting ? TEXT.DELETING : TEXT.DELETE_ACTION}
                    </button>
                </div>
            </div>
        </Modal>
    );
};

export default DeleteDependentModal;
