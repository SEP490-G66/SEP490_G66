import { useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import BackLink from "@/components/navigation/BackLink";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { money, dmy, useSubmit } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton } from "@/components/cashier/cashierUi";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { choosePaymentOption, getPaymentAccount } from "@/services/cashierService";
import { OPTION, depositRequiredOf } from "@/utils/cashier";
import { DEPOSIT_POLICY } from "@/utils/depositPolicy";
import { cx } from "@/utils/cx";
import { CASHIER_SETUP_TEXT as S, CASHIER_TEXT as TEXT } from "@/utils/messages";
import { ROUTES, getCashierAccountRoute } from "@/utils/routes";

// Order on the screen: deposit first (the usual choice for long treatments), then per session, then all at once
const OPTIONS = [OPTION.DEPOSIT, OPTION.PERIODS, OPTION.FULL];

// The deposit policy of the plan's services decides the options: REQUIRED leaves only the deposit, NONE has no deposit
const allowedOptionsOf = (plan) =>
    plan.depositPolicy === DEPOSIT_POLICY.REQUIRED ? [OPTION.DEPOSIT] : plan.depositPolicy === DEPOSIT_POLICY.ALLOWED ? OPTIONS : [OPTION.PERIODS, OPTION.FULL];

const percentOf = (amount, price) => (price > 0 ? Math.round((amount * 1000) / price) / 10 : 0);

const Row = ({ label, value, strong, tone }) => (
    <div className="flex items-baseline justify-between gap-4 py-1 text-body-sm">
        <span className={strong ? "font-semibold text-ink" : "text-muted"}>{label}</span>
        <span className={cx("num whitespace-nowrap", strong ? "font-semibold text-ink" : "text-ink", tone)}>{value}</span>
    </div>
);

// What has to be paid at the desk as soon as the option is confirmed (BR-TT-01, BR-TT-04)
const collectNowOf = (plan, option, depositAmount) => {
    if (option === OPTION.FULL) return Math.max(0, plan.planPrice - plan.paidTotal);
    const finishedDue = plan.periods.filter((p) => p.finished).reduce((s, p) => s + p.amount, 0);
    if (option === OPTION.DEPOSIT) return Math.max(depositAmount, finishedDue);
    return finishedDue;
};

// Thiết lập phương án thanh toán: the receptionist agrees with the patient how one plan is paid, before any money is
// due. The deposit comes from the deposit policy of each service or variant; each đợt is one treatment session.
// Once saved it cannot change.
const CashierPaymentOption = () => {
    const { patientId, planId } = useParams();
    const navigate = useNavigate();
    const lock = useCashShiftLock();
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);
    // null = the first option the plan allows
    const planKey = `${patientId}|${planId}`;
    const [choice, setChoice] = useState(null);
    const [choiceFor, setChoiceFor] = useState(planKey);
    if (choiceFor !== planKey) {
        setChoiceFor(planKey);
        setChoice(null);
    }
    const planRef = useRef(planKey);
    useEffect(() => {
        planRef.current = planKey;
    }, [planKey]);

    usePageTitle(S.DOC_TITLE);

    useEffect(() => {
        let active = true;
        getPaymentAccount(patientId).then((account) => active && setResult({ key: `${planKey}|${version}`, account }));
        return () => {
            active = false;
        };
    }, [patientId, planKey, version]);

    const loading = result?.key !== `${planKey}|${version}`;
    const view = !loading && result?.account.success ? result.account.data : null;
    const plan = view?.plans.find((p) => p.id === Number(planId)) ?? null;
    const locked = Boolean(plan?.option);
    const allowed = plan ? allowedOptionsOf(plan) : OPTIONS;
    const picked = choice && allowed.includes(choice) ? choice : allowed[0];
    const shown = locked ? plan.option : picked;
    // A chosen plan keeps the deposit fixed then; before that the deposit the services' policy gives now
    const depositAmount = !plan ? 0 : locked ? depositRequiredOf(plan) : plan.suggestedDeposit;
    const depositRate = plan ? percentOf(depositAmount, plan.planPrice) : 0;
    // The other things the patient owes now are listed above the plan, as on the till
    const otherVisits = view?.visits.filter((v) => v.remaining > 0) ?? [];

    const [busy, submit] = useSubmit(async () => {
        const forPlan = planKey;
        const saved = await choosePaymentOption({ patientId: Number(patientId), planId: Number(planId), option: picked });
        if (planRef.current !== forPlan) return;
        if (!saved.success) {
            toast.error(saved.message);
            setVersion((v) => v + 1);
            return;
        }
        toast.success(S.SAVED);
        navigate(getCashierAccountRoute(patientId));
    });

    const crumbs = [{ label: TEXT.CRUMB }, { label: TEXT.LIST_TITLE, href: ROUTES.RECEPTION_PAYMENTS }, { label: S.TITLE }];
    const collectNow = plan ? collectNowOf(plan, shown, depositAmount) + otherVisits.reduce((s, v) => s + v.ceiling, 0) : 0;

    return (
        <div className="app-content min-h-full space-y-5">
            <div>
                <div className="mb-2 flex items-center gap-3">
                    <BackLink to={ROUTES.RECEPTION_PAYMENTS} label={TEXT.BACK_LIST_LABEL} />
                    <Breadcrumb items={crumbs} className="min-w-0 flex-wrap wrap-anywhere" />
                </div>
                <h1 className="page-title">{S.TITLE}</h1>
                <p className="page-description">{S.DESC}</p>
            </div>
            {loading ? (
                <PageSkeleton />
            ) : !plan ? (
                <LoadError onRetry={() => setVersion((v) => v + 1)} />
            ) : (
                <>
                    <section className="rounded-xl border border-border bg-canvas px-5 py-4">
                        <p className="font-semibold text-ink">{view.name}</p>
                        <p className="text-caption text-muted">
                            <span className="num">{view.code}</span> · {plan.name}
                        </p>
                        <span className={cx("badge mt-2", locked ? "badge-info" : "badge-success")}>{locked ? S.LOCKED(TEXT.OPTIONS[plan.option]) : S.AGREED}</span>
                    </section>
                    <ShiftLockAlert lock={lock} />
                    <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1.7fr)_minmax(20rem,1fr)]">
                        <div className="space-y-5">
                            {otherVisits.map((v, index) => (
                                <section key={v.id} className="rounded-xl border border-border bg-canvas p-5">
                                    <div className="flex items-baseline justify-between gap-4">
                                        <h2 className="section-title">
                                            {index + 1}. {v.services.map((s) => s.name).join(", ")}
                                        </h2>
                                        <span className="num font-semibold text-ink">{money(v.amount)}</span>
                                    </div>
                                    <p className="mt-3 rounded-lg bg-surface-tint px-3 py-2.5 text-caption text-muted">{S.VISIT_NOTE(dmy(v.date), money(v.remaining))}</p>
                                </section>
                            ))}
                            <section className="rounded-xl border border-border bg-canvas p-5">
                                <div className="flex items-baseline justify-between gap-4">
                                    <h2 className="section-title">
                                        {otherVisits.length + 1}. {plan.name}
                                    </h2>
                                    <span className="num font-semibold text-ink">{money(plan.planPrice)}</span>
                                </div>
                                <fieldset className="mt-4" disabled={locked}>
                                    <legend className="label mb-2">{S.OPTION}</legend>
                                    {OPTIONS.filter((option) => option !== OPTION.DEPOSIT || plan.depositPolicy !== DEPOSIT_POLICY.NONE || shown === OPTION.DEPOSIT).map((option) => (
                                        <label
                                            key={option}
                                            className={cx(
                                                "flex items-center gap-2.5 py-1.5 text-body-sm",
                                                (locked && shown !== option) || (!locked && !allowed.includes(option)) ? "cursor-not-allowed opacity-50" : "cursor-pointer",
                                            )}
                                        >
                                            <input
                                                type="radio"
                                                name="payment-option"
                                                className="accent-primary"
                                                checked={shown === option}
                                                disabled={!locked && !allowed.includes(option)}
                                                onChange={() => setChoice(option)}
                                            />
                                            <span className="text-ink">{S.OPTIONS[option](plan.periods.length)}</span>
                                        </label>
                                    ))}
                                </fieldset>
                                {shown === OPTION.DEPOSIT && (
                                    <div className="mt-4 rounded-lg border border-border p-4">
                                        <div className="flex flex-wrap items-center justify-between gap-2">
                                            <h3 className="font-semibold text-ink">{S.DEPOSIT_TITLE}</h3>
                                            {S.DEPOSIT_POLICY[plan.depositPolicy] && (
                                                <span className={cx("badge", plan.depositPolicy === DEPOSIT_POLICY.REQUIRED ? "badge-warning" : "badge-info")}>
                                                    {S.DEPOSIT_POLICY[plan.depositPolicy]}
                                                </span>
                                            )}
                                        </div>
                                        <Row label={S.DEPOSIT_RATE} value={`${depositRate}%`} />
                                        <Row label={S.DEPOSIT_AMOUNT} value={money(depositAmount)} strong />
                                        {plan.depositPurpose && (
                                            <p className="py-1 text-body-sm">
                                                <span className="text-muted">{S.DEPOSIT_PURPOSE}: </span>
                                                <span className="text-ink">{plan.depositPurpose}</span>
                                            </p>
                                        )}
                                        <p className="mt-2 rounded-lg bg-surface-tint px-3 py-2.5 text-caption text-muted">{S.DEPOSIT_NOTE}</p>
                                    </div>
                                )}
                                {shown === OPTION.FULL ? (
                                    <p className="mt-4 rounded-lg bg-surface-tint px-3 py-2.5 text-caption text-muted">{S.FULL_NOTE}</p>
                                ) : (
                                    <>
                                        <h3 className="mt-5 border-t border-border pt-4 font-semibold text-ink">{S.PERIODS_TITLE(plan.periods.length)}</h3>
                                        <div className="mt-2 space-y-2">
                                            {plan.periods.map((p) => (
                                                <div key={p.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border px-4 py-3">
                                                    <div className="min-w-0">
                                                        <p className="font-semibold text-ink">
                                                            {TEXT.PERIOD_LABEL(p.seq)} · {p.name || plan.name}
                                                        </p>
                                                        <p className="text-caption text-muted">{p.date ? dmy(p.date) : S.NO_DATE}</p>
                                                    </div>
                                                    <div className="flex items-center gap-3">
                                                        <LabelBadge map={TEXT.PERIOD_STATUS} value={p.status} />
                                                        <span className="num font-semibold text-ink">{money(p.amount)}</span>
                                                    </div>
                                                </div>
                                            ))}
                                        </div>
                                    </>
                                )}
                            </section>
                        </div>
                        <aside className="rounded-xl border border-border bg-canvas p-5 xl:sticky xl:top-4" aria-labelledby="setup-summary-title">
                            <h2 id="setup-summary-title" className="section-title mb-2">
                                {S.SUMMARY}
                            </h2>
                            {otherVisits.map((v) => (
                                <Row key={v.id} label={v.services.map((s) => s.name).join(", ")} value={money(v.remaining)} />
                            ))}
                            <Row label={plan.name} value={money(plan.planPrice)} />
                            <div className="my-2 border-t border-border" />
                            {shown === OPTION.DEPOSIT && <Row label={S.DEPOSIT} value={money(depositAmount)} />}
                            {shown === OPTION.FULL ? (
                                <Row label={TEXT.OPTIONS[OPTION.FULL]} value={money(plan.planPrice)} />
                            ) : (
                                plan.periods.map((p) => <Row key={p.id} label={TEXT.PERIOD_LABEL(p.seq)} value={money(p.amount)} />)
                            )}
                            <div className="my-3 border-t border-border" />
                            <p className="text-caption text-muted">{S.COLLECT_NOW}</p>
                            <p className="num font-heading text-heading-2 font-bold text-ink">{money(collectNow)}</p>
                            {!locked && (
                                <>
                                    <p className="mt-2 text-caption text-muted">{S.NOT_MONEY_YET}</p>
                                    <p className="text-caption text-muted">{TEXT.OPTION_LOCK_NOTE}</p>
                                    <button type="button" className="btn btn-primary mt-3 h-11 w-full" disabled={!lock.open || busy} onClick={submit}>
                                        {busy && <span className="btn-spinner" aria-hidden />}
                                        {TEXT.CONFIRM_OPTION}
                                    </button>
                                </>
                            )}
                            {locked && (
                                <button type="button" className="btn btn-primary mt-3 h-11 w-full" onClick={() => navigate(getCashierAccountRoute(patientId))}>
                                    {S.GO_COLLECT}
                                </button>
                            )}
                        </aside>
                    </div>
                </>
            )}
        </div>
    );
};

export default CashierPaymentOption;
