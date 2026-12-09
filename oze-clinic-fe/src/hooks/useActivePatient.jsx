import { useSyncExternalStore } from "react";
import { getActivePatientId, setActivePatientId, subscribeToActivePatient } from "@/services/activePatientStore";

// The selected profile id (null = the account holder) and its setter
export default function useActivePatient() {
    const activePatientId = useSyncExternalStore(subscribeToActivePatient, getActivePatientId);
    return [activePatientId, setActivePatientId];
}
