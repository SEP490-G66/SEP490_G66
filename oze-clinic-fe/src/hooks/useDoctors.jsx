import { useEffect, useState } from "react";
import { getDoctors } from "@/services/doctorService";

// Active doctors read from the database; null while they load, [] when they could not be loaded
export default function useDoctors() {
    const [doctors, setDoctors] = useState(null);

    useEffect(() => {
        let active = true;
        getDoctors().then((result) => active && setDoctors(result.success ? result.data : []));
        return () => {
            active = false;
        };
    }, []);

    return doctors;
}
