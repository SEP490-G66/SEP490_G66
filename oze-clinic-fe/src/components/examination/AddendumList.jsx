// Notes added to a locked visit ("Bổ sung"), oldest first. addenda: [{ id, type, content, author, at }] (toAddendum).
// compact: the lines under a visit of the record list; otherwise boxed, as in the visit detail.
const AddendumList = ({ addenda, compact = false }) => (
    <ul className="flex flex-col gap-2">
        {addenda.map((addendum, index) => (
            <li key={addendum.id ?? index} className={compact ? "border-l-2 border-border pl-3" : "rounded-md bg-surface-tint px-3 py-2.5"}>
                <p className="text-caption text-muted">
                    <span className="font-semibold text-body">{addendum.type}</span>
                    {[addendum.author, addendum.at].filter(Boolean).map((part) => ` · ${part}`)}
                </p>
                <p className="whitespace-pre-line text-body-sm text-ink">{addendum.content}</p>
            </li>
        ))}
    </ul>
);

export default AddendumList;
