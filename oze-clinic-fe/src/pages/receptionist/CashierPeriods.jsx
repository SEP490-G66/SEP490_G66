import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { Card } from "@/components/reception/shared";
import { money } from "@/components/reception/receptionUtils";
import { LoadError, Stat, Stats } from "@/components/cashier/cashierUi";
import PeriodCard from "@/components/cashier/PeriodCard";
import PlanPicker from "@/components/cashier/PlanPicker";
import { actionOf } from "@/components/cashier/planActions";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { getPlan } from "@/services/cashierService";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";

const CRUMBS = [{ label: TEXT.CRUMB }, { label: TEXT.PERIODS_TITLE }];

// Thanh toán theo đợt: every period (treatment session) of a plan with its money; "Thu tiền" opens Ghi nhận with it added
const CashierPeriods = () => {
    const [params, setParams] = useSearchParams();
    const patientId = params.get("patient") ?? "";
    const planId = params.get("plan") ?? "";
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);

    usePageTitle(TEXT.PERIODS_DOC_TITLE);

    const key = `${patientId}|${planId}|${version}`;
    useEffect(() => {
        if (!patientId || !planId) return undefined;
        let active = true;
        getPlan({ patientId, planId }).then((response) => active && setResult({ key, ...response }));
        return () => {
            active = false;
        };
    }, [patientId, planId, key]);

    const current = result?.key === key ? result : null;
    const plan = current?.success ? current.data : null;

    const pick = ({ patientId: nextPatient, planId: nextPlan }, replace = false) => {
        const next = new URLSearchParams();
        if (nextPatient) next.set("patient", nextPatient);
        if (nextPlan) next.set("plan", nextPlan);
        setParams(next, { replace });
    };

    const action = plan ? actionOf(Number(patientId), plan) : null;

    return (
        <div className="app-content min-h-full space-y-5">
            <div>
                <Breadcrumb items={CRUMBS} className="mb-2" />
                <h1 className="page-title">{TEXT.PERIODS_TITLE}</h1>
            </div>
            <Card>
                <div className="px-5 py-4">
                    <PlanPicker idPrefix="periods" patientId={patientId} planId={planId} emptyText={TEXT.NO_CHOSEN_PLAN} onChange={pick} />
                </div>
            </Card>
            {!patientId || !planId ? (
                <p className="rounded-xl border border-border bg-canvas px-6 py-10 text-center text-body-sm text-muted">{TEXT.PICK_FIRST}</p>
            ) : !current ? (
                <div className="skeleton h-48 rounded-xl" />
            ) : !plan ? (
                <LoadError onRetry={() => setVersion((v) => v + 1)} />
            ) : (
                <>
                    <Stats three>
                        <Stat label={TEXT.PRICE} value={money(plan.planPrice)} />
                        <Stat label={TEXT.REACHED} value={money(plan.reachedAmount)} />
                        <Stat label={TEXT.STILL_DUE} value={money(plan.currentDue)} tone="primary" />
                    </Stats>
                    <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(16rem,20rem)]">
                        <div className="grid content-start gap-3 sm:grid-cols-2 2xl:grid-cols-3">
                            {plan.periods.map((p) => (
                                <PeriodCard key={p.id} patientId={Number(patientId)} period={p} />
                            ))}
                        </div>
                        <Card title={TEXT.OPTION_INFO} className="self-start lg:sticky lg:top-22">
                            <div className="space-y-3 px-5 py-4 text-body-sm">
                                <p className="text-body">{action.line}</p>
                                <dl className="grid grid-cols-[1fr_auto] gap-x-4 gap-y-1">
                                    <dt className="text-muted">{TEXT.PAID}</dt>
                                    <dd className="num m-0 text-right text-ink">{money(plan.paidTotal)}</dd>
                                    {plan.refundable > 0 && (
                                        <>
                                            <dt className="text-muted">{TEXT.PLAN_REFUND}</dt>
                                            <dd className="num m-0 text-right text-ink">{money(plan.refundable)}</dd>
                                        </>
                                    )}
                                </dl>
                            </div>
                        </Card>
                    </div>
                </>
            )}
        </div>
    );
};

export default CashierPeriods;
