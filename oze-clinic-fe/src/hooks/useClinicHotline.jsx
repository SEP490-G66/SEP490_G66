import { useEffect, useState } from "react";
import { getCachedHotline, loadClinicContact } from "@/services/clinicContactService";

// The clinic hotline { display, tel } from the System Settings; null while loading, when it fails or is not set.
const useClinicHotline = () => {
    const [hotline, setHotline] = useState(getCachedHotline);

    useEffect(() => {
        let active = true;
        loadClinicContact().then((contact) => {
            if (active) setHotline(contact.hotline);
        });
        return () => {
            active = false;
        };
    }, []);

    return hotline;
};

export default useClinicHotline;
