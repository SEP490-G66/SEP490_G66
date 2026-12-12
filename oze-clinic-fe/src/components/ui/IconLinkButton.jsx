import { Link } from "react-router-dom";
import { cx } from "@/utils/cx";

// Square icon-only action used in table "Thao tác" columns (xem, tải lại, xoá, hoàn tiền).
// Pass `to` for a link or `onClick` for a button; label is read by screen readers and shown as a tooltip.
// variant: the button colour (default btn-secondary). stackLabel: inside a .table-stack table shown as cards (no hover,
// so no tooltip), the label is written next to the icon; pass a string to write a shorter text than the label.
const IconLinkButton = ({ icon: Icon, label, to, state, onClick, disabled, className, variant = "btn-secondary", stackLabel = false }) => {
    const classes = cx(
        "btn btn-icon",
        variant,
        stackLabel ? "size-9 max-md:h-11 @max-[56rem]:w-auto @max-[56rem]:gap-1.5 @max-[56rem]:px-3" : "size-9 max-md:size-11",
        className,
    );
    const content = (
        <>
            <Icon className="size-4" aria-hidden="true" />
            {stackLabel && (
                <span className="hidden @max-[56rem]:inline" aria-hidden="true">
                    {typeof stackLabel === "string" ? stackLabel : label}
                </span>
            )}
        </>
    );
    return to ? (
        <Link to={to} state={state} className={classes} aria-label={label} title={label}>
            {content}
        </Link>
    ) : (
        <button type="button" className={classes} aria-label={label} title={label} disabled={disabled} onClick={onClick}>
            {content}
        </button>
    );
};

export default IconLinkButton;
