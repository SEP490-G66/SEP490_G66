import { useState } from "react";
import { PencilLine, Plus, Trash2, Users } from "lucide-react";
import BookingStateBox from "@/components/booking/BookingStateBox";
import DeleteDependentModal from "@/components/patient/DeleteDependentModal";
import DependentFormModal from "@/components/patient/DependentFormModal";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import useActivePatient from "@/hooks/useActivePatient";
import useAsync from "@/hooks/useAsync";
import { getDependents } from "@/services/dependentService";
import { avatarLetter } from "@/utils/booking";
import { formatDate } from "@/utils/format";
import { BOOKING_TEXT, DEPENDENT_TEXT as TEXT } from "@/utils/messages";

const TITLE_ID = "dependents-title";

const genderText = (gender) => BOOKING_TEXT.GENDER[(gender ?? "").toLowerCase()] ?? "";

const DependentCard = ({ dependent, onEdit, onDelete }) => (
    <li className="flex flex-wrap items-center gap-4 rounded-lg border border-border bg-surface p-4">
        <span className="avatar avatar-lg avatar-soft" aria-hidden="true">
            {avatarLetter(dependent.fullName)}
        </span>
        <div className="min-w-50 flex-1">
            <p className="font-heading text-heading-3 text-ink">{dependent.fullName}</p>
            <p className="text-body-sm text-body">
                {[TEXT.RELATIONSHIPS[dependent.relationship], genderText(dependent.gender), formatDate(dependent.dateOfBirth)].filter(Boolean).join(" · ")}
            </p>
        </div>
        <div className="flex gap-2">
            <button type="button" className="btn btn-secondary min-h-11 md:min-h-0" onClick={() => onEdit(dependent)}>
                <PencilLine className="size-4" aria-hidden="true" />
                {TEXT.EDIT}
                <span className="sr-only"> {dependent.fullName}</span>
            </button>
            <button type="button" className="btn btn-secondary min-h-11 text-danger md:min-h-0" onClick={() => onDelete(dependent)}>
                <Trash2 className="size-4" aria-hidden="true" />
                {TEXT.DELETE}
                <span className="sr-only"> {dependent.fullName}</span>
            </button>
        </div>
    </li>
);

// Family profiles of the signed-in patient: they can book for each of them (Phase 1 of dependents)
const Dependents = () => {
    const [version, setVersion] = useState(0);
    const [dialog, setDialog] = useState(null);
    const [activePatientId, setActivePatientId] = useActivePatient();
    const { loading, error, value } = useAsync(getDependents, [version]);

    const failed = !loading && (Boolean(error) || !value?.success);
    const list = !loading && !failed ? value.data : [];
    const status = loading ? "loading" : failed ? "failed" : "ready";

    const reload = () => setVersion((current) => current + 1);
    const closeDialog = () => setDialog(null);

    const handleDeleted = (id) => {
        if (activePatientId === id) setActivePatientId(null);
        closeDialog();
        reload();
    };

    const addButton = (
        <button type="button" className="btn btn-primary min-h-11 md:min-h-0" onClick={() => setDialog({ type: "form", dependent: null })}>
            <Plus className="size-4" aria-hidden="true" />
            {TEXT.ADD}
        </button>
    );

    return (
        <div className="mx-auto w-full max-w-4xl">
            <PageHeader id={TITLE_ID} title={TEXT.PAGE_TITLE} description={TEXT.PAGE_DESCRIPTION} actions={status === "ready" && list.length > 0 ? addButton : null} />
            {status !== "ready" ? (
                <PageLoadState status={status} onRetry={reload} skeleton="h-48" />
            ) : list.length === 0 ? (
                <section className="card-app">
                    <BookingStateBox icon={Users} title={TEXT.EMPTY_TITLE} headingLevel={2} action={addButton}>
                        {TEXT.EMPTY_TEXT}
                    </BookingStateBox>
                </section>
            ) : (
                <section className="card-app" aria-labelledby={TITLE_ID}>
                    <ul className="flex flex-col gap-3">
                        {list.map((dependent) => (
                            <DependentCard
                                key={dependent.id}
                                dependent={dependent}
                                onEdit={(item) => setDialog({ type: "form", dependent: item })}
                                onDelete={(item) => setDialog({ type: "delete", dependent: item })}
                            />
                        ))}
                    </ul>
                </section>
            )}
            {dialog?.type === "form" && (
                <DependentFormModal
                    dependent={dialog.dependent}
                    onClose={closeDialog}
                    onSaved={() => {
                        closeDialog();
                        reload();
                    }}
                />
            )}
            {dialog?.type === "delete" && <DeleteDependentModal dependent={dialog.dependent} onClose={closeDialog} onDeleted={handleDeleted} />}
        </div>
    );
};

export default Dependents;
