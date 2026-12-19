import { useEffect, useId, useRef, useState } from "react";
import { CircleAlert } from "lucide-react";
import { QUEUE_TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

// "!" after the Ưu tiên / Khẩn cấp badge of a waiting patient: a click shows the reason the receptionist gave.
// level: the label of the level; urgent: red instead of amber
const PriorityReasonButton = ({ reason, level, urgent, patientName }) => {
  const [open, setOpen] = useState(false);
  const boxRef = useRef(null);
  const panelId = useId();

  useEffect(() => {
    if (!open) return undefined;
    const closeOutside = (e) => {
      if (!boxRef.current?.contains(e.target)) setOpen(false);
    };
    const closeOnEscape = (e) => {
      if (e.key === "Escape") setOpen(false);
    };
    document.addEventListener("mousedown", closeOutside);
    document.addEventListener("keydown", closeOnEscape);
    return () => {
      document.removeEventListener("mousedown", closeOutside);
      document.removeEventListener("keydown", closeOnEscape);
    };
  }, [open]);

  if (!reason) return null;
  return (
    <span ref={boxRef} className="relative inline-flex">
      <button
        type="button"
        aria-label={QUEUE_TEXT.SHOW_PRIORITY_REASON(level, patientName)}
        aria-expanded={open}
        aria-controls={open ? panelId : undefined}
        onClick={(e) => {
          e.stopPropagation();
          setOpen((v) => !v);
        }}
        className={cx(
          "inline-grid size-7 place-items-center rounded-full hover:bg-surface-muted focus-visible:outline-2 focus-visible:outline-primary",
          open && "bg-surface-muted",
          urgent ? "text-danger" : "text-warning",
        )}
      >
        <CircleAlert className="size-4" aria-hidden />
      </button>
      {open && (
        <span
          id={panelId}
          role="dialog"
          aria-label={QUEUE_TEXT.PRIORITY_REASON_OF(level)}
          className="absolute left-0 top-8 z-20 block w-64 rounded-lg border border-border bg-white px-3 py-2 font-normal shadow-lg"
        >
          <span className="block text-caption text-muted">
            {QUEUE_TEXT.PRIORITY_REASON_OF(level)}
          </span>
          <span className="block whitespace-normal text-body-sm text-ink">
            {reason}
          </span>
        </span>
      )}
    </span>
  );
};

export default PriorityReasonButton;
