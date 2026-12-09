import { PencilLine } from "lucide-react";
import { Link } from "react-router-dom";
import { avatarLetter, formatPatientLine } from "@/utils/booking";
import { BOOKING_TEXT, DEPENDENT_TEXT } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";

const BookingPatientCard = ({ patient }) => (
    <div className="flex flex-wrap items-center gap-4 rounded-lg border border-border bg-surface-tint p-4">
        <span className="avatar avatar-lg avatar-soft" aria-hidden="true">
            {avatarLetter(patient.fullName)}
        </span>
        <div className="min-w-50 flex-1">
            <p className="font-heading text-heading-3 text-ink">{patient.fullName}</p>
            <p className="text-body-sm text-body">{formatPatientLine(patient)}</p>
        </div>
        {/* A family profile is edited on the dependents page, the holder's own on the profile page */}
        <Link to={patient.dependentId ? ROUTES.DEPENDENTS : ROUTES.PROFILE} className="inline-flex min-h-control items-center gap-1.5 font-medium text-primary">
            <PencilLine className="size-3.5" aria-hidden="true" />
            {patient.dependentId ? DEPENDENT_TEXT.EDIT_DEPENDENT : BOOKING_TEXT.UPDATE_PROFILE}
        </Link>
    </div>
);

export default BookingPatientCard;
