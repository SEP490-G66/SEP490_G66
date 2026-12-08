import { useId } from "react";

// One glossy tooth drawn crown-up; upper-jaw teeth are flipped so the crowns face the bite line.
const TOOTH_PATH =
    "M4 12 Q3 4 9 3 Q12 2 15 4 Q18 2 21 3 Q27 4 26 12 Q26 18 23 21 L22 32 Q21 37 19 36 Q17 35 16 28 L15 24 L14 28 Q13 35 11 36 Q9 37 8 32 L7 21 Q4 18 4 12Z";

// tone: default (white), selected (blue), warning (tooth with findings, amber)
const TONES = {
    default: { mid: "#eef1f4", edge: "#97a3af", stroke: "#8f9ba7" },
    selected: { mid: "#dbeafe", edge: "#3b82f6", stroke: "#2563eb" },
    warning: { mid: "#fef3c7", edge: "#f59e0b", stroke: "#d97706" },
};

const ToothIcon = ({ upper, tone = "default" }) => {
    const id = useId();
    const colors = TONES[tone] ?? TONES.default;
    return (
        <svg viewBox="0 0 30 40" className="block h-auto w-full" aria-hidden="true">
            <defs>
                <radialGradient id={`${id}-body`} cx="0.35" cy="0.25" r="0.85">
                    <stop offset="0%" stopColor="#ffffff" />
                    <stop offset="45%" stopColor={colors.mid} />
                    <stop offset="100%" stopColor={colors.edge} />
                </radialGradient>
            </defs>
            <g transform={upper ? "translate(0 40) scale(1 -1)" : undefined}>
                <path d={TOOTH_PATH} fill={`url(#${id}-body)`} stroke={colors.stroke} strokeWidth="0.9" />
                <ellipse cx="10" cy="8" rx="3.2" ry="2" fill="#ffffff" opacity="0.9" />
            </g>
        </svg>
    );
};

export default ToothIcon;
