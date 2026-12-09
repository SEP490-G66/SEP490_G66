import { useEffect, useState } from "react";
import { UserRound } from "lucide-react";
import DependentFormModal from "@/components/patient/DependentFormModal";
import useActivePatient from "@/hooks/useActivePatient";
import { getDependents } from "@/services/dependentService";
import { DEPENDENT_TEXT as TEXT } from "@/utils/messages";

const SELECT_ID = "booking-for-select";
const SELF = "self";
const ADD = "add";
const MAX_DEPENDENTS = 10;

// "Đặt lịch cho": the account holder or one of their family members; a new member is added right here
const BookingForPicker = () => {
    const [activePatientId, setActivePatientId] = useActivePatient();
    const [dependents, setDependents] = useState(null);
    const [adding, setAdding] = useState(false);

    useEffect(() => {
        let alive = true;
        getDependents().then((result) => alive && setDependents(result.success ? result.data : []));
        return () => {
            alive = false;
        };
    }, []);

    const loaded = dependents !== null;
    const active = loaded ? (dependents.find((item) => item.id === activePatientId) ?? null) : null;

    // The chosen member was removed: back to the holder
    useEffect(() => {
        if (loaded && activePatientId !== null && !active) setActivePatientId(null);
    }, [loaded, activePatientId, active, setActivePatientId]);

    const choose = (event) => {
        const { value } = event.target;
        if (value === ADD) setAdding(true);
        else setActivePatientId(value === SELF ? null : Number(value));
    };

    return (
        <div className="mb-4 flex flex-wrap items-center gap-3 rounded-lg border border-border bg-surface-tint px-4 py-3">
            <UserRound className="size-5 shrink-0 text-primary" aria-hidden="true" />
            <label htmlFor={SELECT_ID} className="font-medium text-ink">
                {TEXT.BOOK_FOR}
            </label>
            <select id={SELECT_ID} className="input min-h-11 w-auto min-w-48 md:min-h-0" value={active ? String(active.id) : SELF} disabled={!loaded} onChange={choose}>
                <option value={SELF}>{TEXT.BOOK_FOR_SELF}</option>
                {(dependents ?? []).map((item) => (
                    <option key={item.id} value={String(item.id)}>
                        {[item.fullName, TEXT.RELATIONSHIPS[item.relationship]].filter(Boolean).join(" · ")}
                    </option>
                ))}
                <option value={ADD} disabled={(dependents?.length ?? 0) >= MAX_DEPENDENTS}>
                    {TEXT.BOOK_FOR_ADD}
                </option>
            </select>
            {active && (
                <p className="w-full text-body-sm text-body" role="status">
                    {TEXT.BOOK_FOR_HINT(active.fullName)}
                </p>
            )}
            {adding && (
                <DependentFormModal
                    dependent={null}
                    onClose={() => setAdding(false)}
                    onSaved={(created) => {
                        setAdding(false);
                        if (!created?.id) return;
                        setDependents((current) => [...(current ?? []), created]);
                        setActivePatientId(created.id);
                    }}
                />
            )}
        </div>
    );
};

export default BookingForPicker;
