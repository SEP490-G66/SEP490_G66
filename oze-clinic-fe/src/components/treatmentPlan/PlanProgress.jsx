// "Tiến độ điều trị   2/3 buổi hoàn thành" with a bar under it
const PlanProgress = ({ done, total, label }) => {
    const percent = total ? Math.round((done / total) * 100) : 0;
    return (
        <div>
            <div className="flex items-center justify-between gap-3 text-sm">
                <span className="text-muted">{label}</span>
                <span className="num font-semibold text-primary">
                    {done}/{total} buổi hoàn thành
                </span>
            </div>
            <div className="mt-2 h-2 overflow-hidden rounded-full bg-border" role="progressbar" aria-valuenow={done} aria-valuemin={0} aria-valuemax={total} aria-label={label}>
                <div className="h-full rounded-full bg-primary" style={{ width: `${percent}%` }} />
            </div>
        </div>
    );
};

export default PlanProgress;
