import ClinicalExamSection from "./ClinicalExamSection";
import RowActions from "./RowActions";

const linkButton = "cursor-pointer rounded text-caption font-semibold outline-none hover:underline focus-visible:shadow-focus";

// "Chẩn đoán xác định": final diagnoses. items: [{ id, code (ICD-10), teeth: ["36"], note }].
// onAdd / onEdit open the diagnosis dialog (owned by the parent). blockedReason: why no diagnosis can be added yet
// (symptoms or tooth conditions not recorded), shown instead of letting the doctor open the dialog.
const DiagnosisSection = ({ items = [], blockedReason = null, onAdd, onEdit, onRemove }) => (
    <ClinicalExamSection
        title="Chẩn đoán xác định"
        action={
            onAdd && (
                <button
                    type="button"
                    className={`${linkButton} text-body-sm text-primary disabled:cursor-not-allowed disabled:text-muted disabled:no-underline`}
                    disabled={Boolean(blockedReason)}
                    title={blockedReason ?? undefined}
                    onClick={onAdd}
                >
                    + Thêm chẩn đoán
                </button>
            )
        }
    >
        {blockedReason && (
            <p role="status" className="mb-3 rounded-lg bg-warning-soft px-3 py-2 text-body-sm text-warning">
                {blockedReason}
            </p>
        )}
        {items.length === 0 ? (
            <p className="py-2 text-center text-muted">Chưa có chẩn đoán. Cần ít nhất một chẩn đoán để chuyển sang lập phương án điều trị.</p>
        ) : (
            <div className="relative overflow-x-auto rounded-lg border border-border">
                <table className="table">
                    <thead>
                        <tr>
                            <th scope="col">Mã ICD-10</th>
                            <th scope="col">Răng liên quan</th>
                            <th scope="col">Mô tả chi tiết</th>
                            <th scope="col">
                                <span className="sr-only">Thao tác</span>
                            </th>
                        </tr>
                    </thead>
                    <tbody>
                        {items.map((item) => (
                            <tr key={item.id}>
                                <td className="min-w-36">
                                    <b className="num font-semibold text-ink">{item.code}</b>
                                    <p className="text-caption text-muted">{item.name}</p>
                                </td>
                                <td>
                                    {item.teeth.length ? (
                                        <span className="flex flex-wrap gap-1">
                                            {item.teeth.map((tooth) => (
                                                <span key={tooth} className="num rounded-md bg-primary-soft px-1.5 py-0.5 text-caption font-semibold text-primary">
                                                    {tooth}
                                                </span>
                                            ))}
                                        </span>
                                    ) : (
                                        "—"
                                    )}
                                </td>
                                <td className="min-w-56">{item.note || "—"}</td>
                                <td className="whitespace-nowrap text-right">
                                    <RowActions label={`chẩn đoán ${item.code}`} onEdit={onEdit && (() => onEdit(item))} onRemove={onRemove && (() => onRemove(item))} />
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
        )}
    </ClinicalExamSection>
);

export default DiagnosisSection;
