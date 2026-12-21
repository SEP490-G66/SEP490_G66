import { useState } from "react";
import ConfirmActionDialog from "@/components/billing/ConfirmActionDialog";
import { newPlanSession, priceSessions, templateSessions } from "@/utils/examination";
import ClinicalExamSection from "./ClinicalExamSection";
import PlanServiceItem from "./PlanServiceItem";
import PlanServicePicker from "./PlanServicePicker";

// A catalog service (and type) put in the plan by the doctor: the sessions of its template (template: [{ content,
// percent }]), or one empty session to fill in
const newPlanService = (entry, template = []) => {
    const stamp = Date.now();
    return {
        id: `plan-${entry.serviceId}-${stamp}`,
        serviceId: entry.serviceId,
        name: entry.name,
        status: "notStarted",
        added: true,
        typeId: entry.typeId ?? "",
        quantity: 1,
        sessions: template.length
            ? templateSessions(template, `session-${entry.serviceId}-${stamp}`, entry.typeId ?? "")
            : [newPlanSession(`session-${entry.serviceId}-${stamp}`)],
    };
};

const isFixed = (session) => session.status === "done" || Boolean(session.lockReason);
// Something typed in a session that taking the service out would lose
const hasContent = (service) => service.sessions.some((session) => session.title.trim() || session.note.trim() || session.date);

// "Phương án điều trị theo dịch vụ": the services the doctor decides to treat after the examination, in treatment order,
// each with its sessions. A new plan starts with the services the patient booked as a suggestion: the doctor keeps, changes
// or takes them out, and adds others from the catalog (PlanServicePicker).
// services: see utils/examination; typeOptionsOf(service) -> [{ id, name, price, unit }]; priceOf(service) -> its cost
// from the price list (type price × quantity, null = unknown); groupNameOf(service) -> the service's own name. The cost
// is planned per service and split over its sessions (see priceSessions); the doctor does not type it.
// templateOf(service) -> [{ content, percent }]: the service's treatment template (sessions and share of the cost), [] = none.
// catalog / catalogFailed: the services that can be added, or the catalog could not be loaded.
// expandedIds: the services shown open (each opens and closes on its own; onToggle(serviceId) flips one).
// errors: result of validatePlan (shown after a submit attempt).
// onChange receives the whole updated services list; onAdd(service) after a service is added, so the page can open it.
const PlanServiceList = ({ services = [], catalog = [], catalogFailed = false, typeOptionsOf, priceOf, groupNameOf, templateOf = () => [], expandedIds = [], errors, onToggle, onChange, onAdd }) => {
    const [removing, setRemoving] = useState(null);

    const move = (index, offset) => {
        const next = [...services];
        [next[index], next[index + offset]] = [next[index + offset], next[index]];
        onChange(next);
    };

    // A change to one service; its sessions' shares of the cost are worked out again
    const updateService = (serviceId, update) =>
        onChange(
            services.map((service) => {
                if (service.id !== serviceId) return service;
                const next = update(service);
                return priceSessions(next, priceOf(next));
            }),
        );

    // Choosing a type of a service planned from scratch (nothing done, dated or noted yet) fills its sessions in from
    // that type's template, when it has one
    const changeType = (serviceId, typeId) =>
        updateService(serviceId, (service) => {
            const next = { ...service, typeId, sessions: service.sessions.map((session) => (session.lockReason ? session : { ...session, typeId })) };
            const template = templateOf(next);
            const untouched = !service.sessions.some((session) => isFixed(session) || session.date || session.note?.trim());
            return template.length && untouched ? { ...next, sessions: templateSessions(template, `session-${service.serviceId}-${Date.now()}`, typeId) } : next;
        });

    // quantity: the digits typed ("" while the field is emptied); checked by validatePlan
    const changeQuantity = (serviceId, quantity) => updateService(serviceId, (service) => ({ ...service, quantity }));

    const moveSession = (serviceId, index, offset) =>
        updateService(serviceId, (service) => {
            const sessions = [...service.sessions];
            [sessions[index], sessions[index + offset]] = [sessions[index + offset], sessions[index]];
            return { ...service, sessions };
        });

    const addService = (entry) => {
        const service = newPlanService(entry, templateOf(entry));
        const priced = priceSessions(service, priceOf(service));
        onChange([...services, priced]);
        onAdd?.(priced);
    };

    const removeService = (service) => onChange(services.filter((item) => item.id !== service.id));

    // "Điền lại theo template": the sessions not done or started are filled in again from the template (the type and
    // the quantity stay); the done and started ones stay as they are, before them
    const refill = (serviceId) =>
        updateService(serviceId, (service) => ({
            ...service,
            sessions: [...service.sessions.filter(isFixed), ...templateSessions(templateOf(service), `session-${service.serviceId}-${Date.now()}`, service.typeId ?? "")],
        }));

    return (
        <ClinicalExamSection
            title="Phương án điều trị theo dịch vụ"
            badge={<span className="num rounded-full bg-primary-soft px-2 py-0.5 text-caption font-medium text-primary">{services.length} dịch vụ</span>}
            bodyClassName="flex flex-col gap-3"
        >
            {services.length === 0 ? (
                <p className="py-2 text-center text-muted">Chưa có dịch vụ nào. Thêm dịch vụ cần điều trị từ danh mục bên dưới.</p>
            ) : (
                <ol className="flex flex-col gap-3">
                    {services.map((service, index) => (
                        <PlanServiceItem
                            key={service.id}
                            index={index}
                            service={service}
                            typeOptions={typeOptionsOf(service)}
                            price={priceOf(service)}
                            groupName={groupNameOf(service)}
                            template={templateOf(service)}
                            expanded={expandedIds.includes(service.id)}
                            errors={{
                                service: errors?.services?.[service.id],
                                type: errors?.types?.[service.id],
                                quantity: errors?.quantities?.[service.id],
                                sessions: Object.fromEntries(service.sessions.filter((session) => errors?.sessions?.[session.id]).map((session) => [session.id, errors.sessions[session.id]])),
                            }}
                            canMoveUp={index > 0}
                            canMoveDown={index < services.length - 1}
                            onToggle={() => onToggle(service.id)}
                            onMoveUp={() => move(index, -1)}
                            onMoveDown={() => move(index, 1)}
                            // Booked or added, a service is taken out only before any of its sessions is done or started
                            onRemove={
                                service.sessions.some(isFixed) ? undefined : () => (hasContent(service) ? setRemoving(service) : removeService(service))
                            }
                            onChangeType={(typeId) => changeType(service.id, typeId)}
                            onChangeQuantity={(quantity) => changeQuantity(service.id, quantity)}
                            // Only before a session is done or started: the template is for planning the service from the start
                            onRefill={templateOf(service).length && !service.sessions.some(isFixed) ? () => refill(service.id) : undefined}
                            onAddSession={() =>
                                updateService(service.id, (current) => ({
                                    ...current,
                                    sessions: [...current.sessions, { ...newPlanSession(`session-${Date.now()}`), typeId: current.typeId ?? "" }],
                                }))
                            }
                            onChangeSession={(sessionId, changes) =>
                                updateService(service.id, (current) => ({
                                    ...current,
                                    sessions: current.sessions.map((session) => (session.id === sessionId ? { ...session, ...changes } : session)),
                                }))
                            }
                            onMoveSession={(sessionIndex, offset) => moveSession(service.id, sessionIndex, offset)}
                            onRemoveSession={(sessionId) =>
                                updateService(service.id, (current) => ({ ...current, sessions: current.sessions.filter((session) => session.id !== sessionId) }))
                            }
                        />
                    ))}
                </ol>
            )}
            <PlanServicePicker catalog={catalog} typeOptionsOf={typeOptionsOf} priceOf={priceOf} failed={catalogFailed} onPick={addService} />
            {removing && (
                <ConfirmActionDialog
                    title="Bỏ dịch vụ khỏi phương án?"
                    description={groupNameOf(removing)}
                    body={["Các buổi điều trị đã lập của dịch vụ này (", `${removing.sessions.length} buổi`, ") sẽ bị bỏ cùng dịch vụ."]}
                    closeLabel="Giữ lại"
                    submitLabel="Bỏ dịch vụ"
                    danger
                    onClose={() => setRemoving(null)}
                    onSubmit={() => {
                        removeService(removing);
                        setRemoving(null);
                    }}
                />
            )}
        </ClinicalExamSection>
    );
};

export default PlanServiceList;
