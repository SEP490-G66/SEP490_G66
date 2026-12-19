import { Check } from "lucide-react";
import { cx } from "@/utils/cx";

// "Ảnh chụp" is where files are added, kept pictures removed and the requests sent; "Đối chiếu" checks the files added
const IMAGING_STEPS = ["Tiếp nhận", "Nhập vào máy chụp", "Ảnh chụp", "Đối chiếu"];

// Steps of one patient on "Chụp chiếu"; current is 1-based.
const ImagingSteps = ({ current }) => (
    <ol aria-label="Các bước chụp" className="flex flex-wrap gap-x-6 gap-y-2">
        {IMAGING_STEPS.map((label, index) => {
            const number = index + 1;
            const done = number < current;
            const on = number === current;
            return (
                <li key={label} aria-current={on ? "step" : undefined} className={cx("flex items-center gap-2 text-body-sm", on ? "font-semibold text-ink" : "text-muted")}>
                    <span
                        className={cx(
                            "num flex size-6 items-center justify-center rounded-full text-caption font-semibold",
                            done && "bg-primary text-white",
                            on && "bg-primary text-white ring-2 ring-primary-soft",
                            !done && !on && "bg-surface-muted text-body",
                        )}
                    >
                        {done ? <Check className="size-3.5" aria-hidden="true" /> : number}
                    </span>
                    {label}
                </li>
            );
        })}
    </ol>
);

export default ImagingSteps;
