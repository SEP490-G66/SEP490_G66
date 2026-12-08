import SegmentedControl from "@/components/ui/SegmentedControl";
import { cx } from "@/utils/cx";
import { ADULT_CHART, CHART_TYPE, CHILD_CHART, toothLabel } from "@/utils/examination";
import ClinicalExamSection from "./ClinicalExamSection";
import ToothIcon from "./ToothIcon";

const CHART_OPTIONS = [
    { value: CHART_TYPE.ADULT, label: "Người lớn (11–48)" },
    { value: CHART_TYPE.CHILD, label: "Trẻ em (51–85)" },
];

// A tooth with at least one finding is highlighted; the findings themselves are in "Tình trạng răng hiện tại".
const ToothBox = ({ tooth, upper, entries, selected, onSelect }) => {
    const count = entries.length;
    const tone = selected ? "selected" : count ? "warning" : "default";
    return (
        <button
            type="button"
            aria-pressed={selected}
            aria-label={`Răng ${tooth}${count ? `, ${count} ghi nhận` : ""}`}
            title={`Răng ${tooth} · ${toothLabel(tooth)}`}
            className={cx(
                "num relative grid min-w-[26px] max-w-[44px] flex-1 cursor-pointer justify-items-center gap-1 rounded-md border px-1 py-1 text-caption leading-none font-semibold outline-none transition-colors focus-visible:shadow-focus",
                selected
                    ? "border-primary bg-primary-soft text-primary"
                    : count
                      ? "border-warning-solid bg-warning-soft text-warning"
                      : "border-transparent text-ink hover:border-primary hover:bg-primary-soft/60",
            )}
            onClick={() => onSelect(tooth)}
        >
            {!upper && <ToothIcon tone={tone} />}
            {tooth}
            {upper && <ToothIcon upper tone={tone} />}
            {count > 1 && (
                <span className="absolute -top-2 -right-1.5 grid size-4 place-items-center rounded-full border-2 border-canvas bg-ink text-[10px] font-bold text-on-primary">
                    {count}
                </span>
            )}
        </button>
    );
};

const JawRow = ({ halves, upper, entriesOf, selectedTooth, onSelectTooth }) => (
    <div className="flex w-full items-center gap-1">
        {halves.map((half, index) => (
            <div key={half[0]} className="contents">
                {index === 1 && <span aria-hidden="true" className="h-14 w-0.5 shrink-0 bg-border-strong" />}
                <div className={cx("flex min-w-0 flex-1 gap-1", index === 0 ? "justify-end" : "justify-start")}>
                    {half.map((tooth) => (
                        <ToothBox key={tooth} tooth={tooth} upper={upper} entries={entriesOf(tooth)} selected={tooth === selectedTooth} onSelect={onSelectTooth} />
                    ))}
                </div>
            </div>
        ))}
    </div>
);

// "Sơ đồ răng" of the exam: adult or primary-teeth chart, every tooth selectable.
// entries: [{ tooth, condition, replaced? }]. children: the panel of the selected tooth.
const ExamDentalChart = ({ entries = [], chartType, onChartTypeChange, selectedTooth, onSelectTooth, children }) => {
    const chart = chartType === CHART_TYPE.CHILD ? CHILD_CHART : ADULT_CHART;
    const entriesOf = (tooth) => entries.filter((entry) => Number(entry.tooth) === tooth);

    return (
        <ClinicalExamSection
            title="Sơ đồ răng"
            action={<SegmentedControl label="Loại sơ đồ răng" options={CHART_OPTIONS} value={chartType} onChange={onChartTypeChange} />}
            bodyClassName="flex flex-col gap-4"
        >
            {/* Teeth grow with the card (up to 44px); below 480px the chart scrolls sideways instead of squeezing. */}
            <div className="overflow-x-auto rounded-[10px] bg-surface-tint px-2 py-3">
                <div className="mx-auto flex w-full min-w-[480px] flex-col items-center gap-1.5">
                <p className="text-caption font-medium text-muted">Hàm trên</p>
                <JawRow halves={chart.upper} upper entriesOf={entriesOf} selectedTooth={selectedTooth} onSelectTooth={onSelectTooth} />
                <span aria-hidden="true" className="my-1 h-px w-full max-w-140 bg-border" />
                <JawRow halves={chart.lower} entriesOf={entriesOf} selectedTooth={selectedTooth} onSelectTooth={onSelectTooth} />
                <p className="text-caption font-medium text-muted">Hàm dưới</p>
                </div>
            </div>
            {chartType === CHART_TYPE.CHILD && <p className="text-caption text-muted">Mặc định sơ đồ trẻ em cho bệnh nhân ≤ 12 tuổi · bác sĩ có thể chuyển tay</p>}
            {children}
        </ClinicalExamSection>
    );
};

export default ExamDentalChart;
