import { CircleAlert } from "lucide-react";
import { QUEUE_TEXT } from "@/utils/messages";

// "!" next to a patient called ahead of others who were waiting before them; the numbers passed over in the tooltip.
// numbers: "1, 2" from the backend (kept for the day), nothing shown when the patient was called in turn
const CalledAheadIcon = ({ numbers }) =>
    numbers ? (
        <span role="img" aria-label={QUEUE_TEXT.CALLED_AHEAD(numbers)} title={QUEUE_TEXT.CALLED_AHEAD(numbers)} className="inline-flex shrink-0 text-warning">
            <CircleAlert className="size-4" aria-hidden />
        </span>
    ) : null;

export default CalledAheadIcon;
