import api from "./api";
import { call } from "./receptionService";

// Family profiles of the signed-in patient: /api/me/dependents. The server's messages are Vietnamese and shown as is.
const URL = "/api/me/dependents";
const READ = { skipErrorPage: true };

const toRequest = (values) => ({
    FullName: values.fullName.trim(),
    DateOfBirth: values.birthdate,
    Gender: values.gender,
    Relationship: values.relationship,
    PhoneNumber: values.phone?.replace(/\s/g, "") || null,
});

// A rejected form (ProblemDetails) or no response carries no message meant for the patient
const result = (response) => (response.success || response.fieldErrors || response.noResponse ? { ...response, message: response.success ? response.message : null } : response);

export const getDependents = async () => {
    const response = await call(() => api.get(URL, READ));
    return response.success ? { ...response, data: response.data ?? [] } : result(response);
};

export const createDependent = async (values) => result(await call(() => api.post(URL, toRequest(values), READ)));

export const updateDependent = async (id, values) => result(await call(() => api.put(`${URL}/${id}`, toRequest(values), READ)));

export const deleteDependent = async (id) => result(await call(() => api.delete(`${URL}/${id}`, READ)));
