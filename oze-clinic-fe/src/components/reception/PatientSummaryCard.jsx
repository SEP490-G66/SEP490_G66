import { Link } from "react-router-dom";
import { CalendarClock, CalendarPlus, Pencil, UserCheck } from "lucide-react";
import Avatar from "@/components/ui/Avatar";
import { dmy } from "./receptionUtils";
import { PATIENT_RECORD_TEXT as TEXT } from "@/utils/messages";
import { genderOf, phoneDisplay } from "@/utils/patientRecord";
import { ROUTES } from "@/utils/routes";

const REASON_IDS = { walkIn: "pr-walk-in-reason", book: "pr-book-reason", schedule: "pr-schedule-reason" };

const ReasonLine = ({ id, block, prefix, onRetry }) => (
    <p id={id} className="flex flex-wrap items-center gap-2 text-body-sm text-body">
        <span>
            {prefix}
            {block.text}
        </span>
        {block.retry && (
            <button type="button" className="btn btn-link h-auto p-0 text-caption" onClick={() => onRetry(block.retry)}>
                {TEXT.RETRY}
            </button>
        )}
        {block.checkIn && (
            <Link to={ROUTES.RECEPTION_CHECK_IN} className="font-semibold text-primary hover:underline">
                {TEXT.GO_CHECK_IN}
            </Link>
        )}
    </p>
);

// Both actions blocked by the same unfinished appointment: one box naming it, what to do for each action, and the way to Check-in
const ScheduleBox = ({ id, walkIn, book }) => (
    <div id={id} className="mt-4 flex flex-wrap items-center gap-4 rounded-lg border border-primary bg-info-soft px-4 py-3">
        <span aria-hidden="true" className="flex size-9 shrink-0 items-center justify-center rounded-md bg-canvas text-primary">
            <CalendarClock className="size-5" />
        </span>
        <div className="min-w-0 flex-1 text-body-sm text-body">
            <p className="font-semibold text-ink">{walkIn.head}</p>
            <ul className="mt-1 list-disc pl-5">
                <li>{walkIn.hint}</li>
                <li>{book.hint}</li>
            </ul>
        </div>
        <Link to={ROUTES.RECEPTION_CHECK_IN} className="btn btn-primary">
            {TEXT.GO_CHECK_IN}
        </Link>
    </div>
);

const PatientSummaryCard = ({ patient, h1Ref, editLink, walkIn, book, walkInRef, bookRef, onRetry }) => {
    const subline = patient
        ? [
              patient.patientCode,
              patient.phoneNumber ? phoneDisplay(patient.phoneNumber) : null,
              genderOf(patient.gender).code ? genderOf(patient.gender).label : null,
              patient.dateOfBirth ? TEXT.BORN_ON(dmy(String(patient.dateOfBirth).slice(0, 10))) : null,
          ].filter(Boolean)
        : [];
    const sameSchedule = Boolean(walkIn?.block?.checkIn && book?.block?.checkIn && walkIn.block.head === book.block.head);
    const sameReason = !sameSchedule && walkIn?.block && book?.block && walkIn.block.text === book.block.text;
    const walkInReason = walkIn?.block ? (sameSchedule ? REASON_IDS.schedule : REASON_IDS.walkIn) : undefined;
    const bookReason = book?.block ? (sameSchedule ? REASON_IDS.schedule : sameReason ? REASON_IDS.walkIn : REASON_IDS.book) : undefined;
    const press = (action) => () => {
        if (!action.block) action.onClick();
    };

    return (
        <section className="rounded-xl border border-border bg-canvas p-5">
            <div className="flex flex-wrap items-start gap-4">
                {patient && <Avatar fullName={patient.fullName} size="lg" />}
                <div className="min-w-0 flex-1">
                    <h1 ref={h1Ref} tabIndex={-1} className="page-title outline-none">
                        {patient?.fullName ?? TEXT.TITLE}
                    </h1>
                    {subline.length > 0 && <p className="num mt-1 text-body-sm text-muted">{subline.join(" · ")}</p>}
                </div>
                {patient && (
                    <div className="flex flex-wrap gap-2">
                        <Link to={editLink.to} state={editLink.state} className="btn btn-secondary">
                            <Pencil className="size-4" aria-hidden="true" /> {TEXT.EDIT}
                        </Link>
                        <button
                            ref={walkInRef}
                            type="button"
                            className="btn btn-secondary"
                            aria-disabled={walkIn.block ? "true" : undefined}
                            aria-describedby={walkInReason}
                            onClick={press(walkIn)}
                        >
                            <UserCheck className="size-4" aria-hidden="true" /> {TEXT.WALK_IN}
                        </button>
                        <button
                            ref={bookRef}
                            type="button"
                            className="btn btn-primary"
                            aria-disabled={book.block ? "true" : undefined}
                            aria-describedby={bookReason}
                            onClick={press(book)}
                        >
                            <CalendarPlus className="size-4" aria-hidden="true" /> {TEXT.BOOK}
                        </button>
                    </div>
                )}
            </div>
            {patient && sameSchedule && <ScheduleBox id={REASON_IDS.schedule} walkIn={walkIn.block} book={book.block} />}
            {patient && !sameSchedule && (walkIn.block || book.block) && (
                <div className="-mx-5 mt-4 space-y-2 border-t border-border px-5 pt-4">
                    {walkIn.block && <ReasonLine id={REASON_IDS.walkIn} block={walkIn.block} prefix={sameReason || !book.block ? "" : TEXT.REASON_PREFIX_WALK_IN} onRetry={onRetry} />}
                    {book.block && !sameReason && <ReasonLine id={REASON_IDS.book} block={book.block} prefix={walkIn.block ? TEXT.REASON_PREFIX_BOOK : ""} onRetry={onRetry} />}
                </div>
            )}
        </section>
    );
};

export default PatientSummaryCard;
