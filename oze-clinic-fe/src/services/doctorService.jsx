import placeholderImage from "@/assets/placeholder/placeholder.svg";
import { DOCTORS_PAGE_INTRO } from "../utils/data/mockDoctors";
import api from "./api";
import { toSearchText } from "./dentalService";
import { call } from "./receptionService";

const LICENSE_PREFIX = "Giấy phép hành nghề số";

// A doctor of the database as the website shows it: photo, introduction and certificates are columns of the doctor
const toPublicDoctor = (row) => ({
    id: row.id,
    fullName: row.fullName.replace(/^BS\.\s*/, ""),
    displayTitle: "Bác sĩ",
    position: row.specialization,
    introduction: row.introduction ?? "",
    certificateLines: row.licenseNumber ? [...(row.certificates ?? []), `${LICENSE_PREFIX} ${row.licenseNumber}`] : (row.certificates ?? []),
    imageUrl: row.imageUrl || placeholderImage,
    certificateImages: [],
    hasProfile: Boolean(row.imageUrl),
});

// Active doctors from the database, those with a photo first; loaded once and shared by the home page, doctor list and search
let doctorsRequest = null;

export const getDoctors = () => {
    if (!doctorsRequest) {
        doctorsRequest = call(() => api.get("/api/doctors", { params: { pageSize: 100 }, skipErrorPage: true })).then((result) => {
            if (!result.success) {
                doctorsRequest = null;
                return result;
            }
            const doctors = (result.data?.items ?? []).map(toPublicDoctor);
            return { ...result, data: [...doctors.filter((doctor) => doctor.hasProfile), ...doctors.filter((doctor) => !doctor.hasProfile)] };
        });
    }
    return doctorsRequest;
};

export const getDoctorsPageIntro = () => DOCTORS_PAGE_INTRO;

export const filterDoctors = (doctors, keyword) => {
    const text = toSearchText(keyword);
    if (!text) return doctors;
    return doctors.filter((doctor) => toSearchText(`${doctor.displayTitle} ${doctor.fullName} ${doctor.position}`).includes(text));
};
