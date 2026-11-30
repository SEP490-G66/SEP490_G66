import ClinicalExamSection from "./ClinicalExamSection";

// Right column of "Kê đơn thuốc": the patient's allergies, to keep in mind while prescribing
const PrescriptionContextCards = ({ allergies = [] }) => (
    <ClinicalExamSection title="Dị ứng">
        {allergies.length ? (
            <ul className="flex flex-wrap gap-2">
                {allergies.map((item) => (
                    <li key={item} className="badge badge-danger">
                        {item}
                    </li>
                ))}
            </ul>
        ) : (
            <p className="text-body-sm text-muted">Không ghi nhận dị ứng.</p>
        )}
    </ClinicalExamSection>
);

export default PrescriptionContextCards;
