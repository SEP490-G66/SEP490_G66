import { DUTY_LABEL } from "@/components/reception/receptionUtils";
import { cx } from "@/utils/cx";

const BADGE = { Working: "badge-info", NotStarted: "badge-neutral", Ended: "badge-danger", OnLeave: "badge-danger" };

// The doctor's shift state of an exam room; X-ray and minor-surgery rooms from the queue have none
const DutyBadge = ({ duty, className }) => (DUTY_LABEL[duty] ? <span className={cx("badge", BADGE[duty], className)}>{DUTY_LABEL[duty]}</span> : null);

export default DutyBadge;
