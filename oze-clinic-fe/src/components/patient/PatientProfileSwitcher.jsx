import { useEffect } from "react";
import { Link } from "react-router-dom";
import { UserRound } from "lucide-react";
import useActivePatient from "@/hooks/useActivePatient";
import useAsync from "@/hooks/useAsync";
import { getDependents } from "@/services/dependentService";
import { DEPENDENT_TEXT as TEXT } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";

const SELECT_ID = "active-patient-select";
const SELF = "self";

// Picks whose profile the patient pages act for: the account holder or one of their dependents
const PatientProfileSwitcher = () => {
    const [activePatientId, setActivePatientId] = useActivePatient();
    const { loading, value } = useAsync(getDependents, []);
    const dependents = !loading && value?.success ? value.data : [];
    const loaded = !loading && Boolean(value?.success);

    // The chosen dependent was removed (or belongs to another session): fall back to the holder
    const missing = loaded && activePatientId !== null && !dependents.some((item) => item.id === activePatientId);
    useEffect(() => {
        if (missing) setActivePatientId(null);
    }, [missing, setActivePatientId]);

    const active = dependents.find((item) => item.id === activePatientId) ?? null;

    return (
        <div className="mx-auto mb-4 flex w-full max-w-4xl flex-wrap items-center gap-3 rounded-lg border border-border bg-surface-tint px-4 py-3">
            <UserRound className="size-5 shrink-0 text-primary" aria-hidden="true" />
            <label htmlFor={SELECT_ID} className="font-medium text-ink">
                {TEXT.SWITCHER_LABEL}
            </label>
            <select
                id={SELECT_ID}
                className="input min-h-11 w-auto min-w-48 md:min-h-0"
                value={active ? String(active.id) : SELF}
                disabled={loading}
                onChange={(event) => setActivePatientId(event.target.value === SELF ? null : Number(event.target.value))}
            >
                <option value={SELF}>{TEXT.SWITCHER_SELF}</option>
                {dependents.map((item) => (
                    <option key={item.id} value={String(item.id)}>
                        {item.fullName}
                    </option>
                ))}
            </select>
            <Link to={ROUTES.DEPENDENTS} className="ml-auto inline-flex min-h-11 items-center font-medium text-primary md:min-h-0">
                {TEXT.SWITCHER_MANAGE}
            </Link>
            {active && (
                <p className="w-full text-body-sm text-body" role="status">
                    {TEXT.ACTING_FOR(active.fullName)}
                </p>
            )}
        </div>
    );
};

export default PatientProfileSwitcher;
