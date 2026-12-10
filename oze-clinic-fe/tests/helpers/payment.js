import { expect as baseExpect } from "@playwright/test";
import { sql, sqlValue } from "./db";

// Shared by the payment timing specs (PTIT, PTIM): test data of plan sessions booked for today, its clean-up, and the
// front desk screens "Check-in hôm nay", "Danh sách thanh toán" and "Thu tiền".

// The local BE (preview, SQL logged to the console) sometimes pauses for many seconds while a page loads: wait longer
export const expect = baseExpect.configure({ timeout: 40_000 });

export const money = (n) => `${new Intl.NumberFormat("vi-VN").format(n)} ₫`;

// Plan sessions of the sample data, one per payment kind (BS. Trần Minh Khoa). service: the service the session is set to
// for the test (put back after), when the sample data has none of that kind.
export const PLANS = {
    // Bọc răng sứ (đặt cọc 30%): buổi đầu 1.500.000 đ, cọc 450.000 đ
    deposit: { patientId: 38, name: "Bệnh nhân Test 3420", code: "BN900019", stageId: 11, service: "DV012", collect: { line: "Tiền cọc", amount: 450000 } },
    // Trám răng (thu trước từng buổi): 400.000 đ
    staged: { patientId: 103, name: "Huỳnh Ngọc Mai", code: "BN000311", stageId: 43, collect: { line: "Đợt 1", amount: 400000 } },
    // Nhổ răng khôn (trả sau)
    after: { patientId: 11, name: "Trịnh Văn Khải", code: "BN000151", stageId: 7, service: "DV004", collect: null },
};

// ---------------------------------------------------------------- data

const TABLES = ["Payments", "Invoices", "InvoiceItems", "ImagingRequests", "Examinations", "QueueEntries", "Appointments", "Patients", "RefundAdjustmentRequests"];
const STAGES = Object.values(PLANS).map((p) => p.stageId);
const nullable = (value) => (value === "NULL" ? "NULL" : `'${value}'`);
const maxId = (table) => Number(sqlValue(`SELECT ISNULL(MAX(Id), 0) FROM ${table}`));

// A copy of appointment 476 (BS. Khoa, today, CONFIRMED) for the plan session, 09:00
export const bookSession = (patientId, stageId) => {
    const cols = sqlValue(
        "SELECT STRING_AGG(QUOTENAME(name), ',') FROM sys.columns WHERE object_id = OBJECT_ID('Appointments') AND is_identity = 0 AND is_computed = 0 AND system_type_id <> 189",
    );
    const values = cols
        .replace("[PatientId]", String(patientId))
        .replace("[TreatmentPlanStageId]", String(stageId))
        .replace("[TimeSlotStart]", "'09:00'")
        .replace("[TimeSlotEnd]", "'09:30'")
        .replace("[CheckInAt]", "NULL")
        .replace("[Status]", "'CONFIRMED'")
        .replace("[Notes]", "N'Playwright'");
    return Number(sqlValue(`INSERT INTO Appointments (${cols}) OUTPUT INSERTED.Id SELECT ${values} FROM Appointments WHERE Id = 476`));
};

// Remembers what a test changes and puts it back. patients: whose invoices and plans to restore; reset: appointments of
// the sample data the test checks in, set back to CONFIRMED.
export const createRun = ({ patients, reset = [] }) => {
    const run = { max: {}, snapshot: null };
    return {
        // Id of the last payment before the test: the ones above were taken by it
        maxPayment: () => run.max.Payments,
        prepare() {
            for (const table of TABLES) run.max[table] = maxId(table);
            const ids = patients.join(",");
            run.snapshot = {
                invoices: sql(`SELECT Id, PaidAmount, PaymentStatus FROM Invoices WHERE PatientId IN (${ids})`),
                plans: sql(`SELECT Id, Status, ISNULL(PaymentOption, 'NULL'), ISNULL(CAST(DepositAmount AS varchar), 'NULL') FROM TreatmentPlans WHERE PatientId IN (${ids})`),
                sessions: sql("SELECT Id, ISNULL(CAST(CashCollected AS varchar), 'NULL') FROM CashSessions WHERE Status = 'Open'"),
                stages: sql(
                    `SELECT Id, StageStatus, ISNULL(CAST(AppointmentId AS varchar), 'NULL'), ISNULL(CONVERT(varchar(30), ActualDate, 126), 'NULL'), ISNULL(CAST(PerformedByDoctorId AS varchar), 'NULL'), ISNULL(CAST(ServiceId AS varchar), 'NULL') FROM TreatmentPlanStages WHERE Id IN (${STAGES})`,
                ),
            };
            // Each session is one not started yet (the desk holds only those for money), of the service under test
            sql(`UPDATE TreatmentPlanStages SET StageStatus = 'Scheduled' WHERE Id IN (${STAGES})`);
            for (const plan of Object.values(PLANS).filter((p) => p.service)) {
                sql(`UPDATE TreatmentPlanStages SET ServiceId = (SELECT Id FROM Services WHERE ServiceCode = '${plan.service}') WHERE Id = ${plan.stageId}`);
            }
            for (const id of reset) sql(`UPDATE Appointments SET Status = 'CONFIRMED', CheckInAt = NULL, TimeSlotStart = '09:00' WHERE Id = ${id}`);
        },
        cleanUp() {
            if (!run.snapshot) return; // prepare() did not finish: nothing was changed
            const m = run.max;
            const created = `SELECT Id FROM Appointments WHERE Id > ${m.Appointments}`;
            const touched = [created, ...reset.map((id) => `SELECT ${id}`)].join(" UNION ");
            const exams = `SELECT Id FROM Examinations WHERE Id > ${m.Examinations}`;
            const imaging = `SELECT Id FROM ImagingRequests WHERE Id > ${m.ImagingRequests}`;
            const s = run.snapshot;
            const statements = [
                `DELETE FROM RefundAdjustmentRequests WHERE Id > ${m.RefundAdjustmentRequests}`,
                `DELETE FROM Payments WHERE Id > ${m.Payments}`,
                `DELETE FROM InvoiceItems WHERE Id > ${m.InvoiceItems}`,
                `DELETE FROM Invoices WHERE Id > ${m.Invoices}`,
                `DELETE FROM ImagingResults WHERE ImagingRequestId IN (${imaging})`,
                `DELETE FROM ImagingCaptures WHERE ImagingRequestId IN (${imaging})`,
                `DELETE FROM ImagingRequests WHERE Id > ${m.ImagingRequests}`,
                ...["ExaminationToothFindings", "ClinicalDiagnoses", "ClinicalRecordAddenda", "FollowUpContacts", "DocumentRequests", "Prescriptions"].map(
                    (table) => `DELETE FROM ${table} WHERE ExaminationId IN (${exams})`,
                ),
                `DELETE FROM Examinations WHERE Id > ${m.Examinations}`,
                `DELETE FROM QueueEntries WHERE Id > ${m.QueueEntries} OR AppointmentId IN (${touched})`,
                `UPDATE TreatmentPlanStages SET AppointmentId = NULL WHERE AppointmentId IN (${created})`,
                `DELETE FROM AppointmentServices WHERE AppointmentId IN (${created})`,
                `DELETE FROM AppointmentChangeRequests WHERE AppointmentId IN (${created})`,
                `DELETE FROM Appointments WHERE Id > ${m.Appointments}`,
                `DELETE FROM PatientMedicalProfiles WHERE PatientId > ${m.Patients}`,
                `DELETE FROM Patients WHERE Id > ${m.Patients}`,
                ...reset.map((id) => `UPDATE Appointments SET Status = 'CONFIRMED', CheckInAt = NULL WHERE Id = ${id}`),
                ...s.invoices.map(([id, paid, status]) => `UPDATE Invoices SET PaidAmount = ${paid}, PaymentStatus = '${status}' WHERE Id = ${id}`),
                ...s.plans.map(
                    ([id, status, option, deposit]) => `UPDATE TreatmentPlans SET Status = '${status}', PaymentOption = ${nullable(option)}, DepositAmount = ${deposit} WHERE Id = ${id}`,
                ),
                ...s.sessions.map(([id, cash]) => `UPDATE CashSessions SET CashCollected = ${cash} WHERE Id = ${id}`),
                ...s.stages.map(
                    ([id, status, appointment, actual, doctor, service]) =>
                        `UPDATE TreatmentPlanStages SET StageStatus = '${status}', AppointmentId = ${appointment}, ActualDate = ${nullable(actual)}, PerformedByDoctorId = ${doctor}, ServiceId = ${service} WHERE Id = ${id}`,
                ),
            ];
            sql(`SET XACT_ABORT ON; BEGIN TRAN; ${statements.join("; ")}; COMMIT`);
            run.snapshot = null;
        },
    };
};

// ---------------------------------------------------------------- screens

export const checkInPage = async (page, code) => {
    await page.goto("/reception/check-in");
    await page.locator("#ci-search").fill(code);
};

export const rowOf = (page, appointmentId) => page.locator("tr").filter({ has: page.locator(`[data-row-action="checkin-${appointmentId}"]`) });
export const rowByCode = (page, code) => page.locator("tbody tr").filter({ hasText: code });

// "Danh sách thanh toán" after a search by code, once loaded: the patient's rows (none when nothing is owed)
export const paymentsRows = async (page, code) => {
    await page.goto("/reception/payments");
    await expect(page.locator("tbody .skeleton")).toHaveCount(0);
    await page.locator("#cashier-search").fill(code);
    await page.waitForResponse((response) => response.url().includes("/api/cashier/patients?") && response.url().includes(code));
    await expect(page.locator("tbody .skeleton")).toHaveCount(0);
    return page.locator("tbody tr").filter({ hasText: code });
};

export const paymentsRow = async (page, code) => {
    const row = await paymentsRows(page, code);
    await expect(row).toHaveCount(1);
    return row;
};

// Collects `amount` in cash for the line whose name starts with `line` on the patient's "Thu tiền" screen
export const collect = async (page, patientId, line, amount) => {
    if (!page.url().includes(`/reception/payments/${patientId}`)) await page.goto(`/reception/payments/${patientId}`);
    const pick = page.getByRole("checkbox", { name: new RegExp(`^Chọn ${line}`) });
    await expect(pick).toBeVisible();
    // Only the line under test: the screen may pick other open lines by itself
    const others = page.getByRole("checkbox", { name: /^Chọn / });
    for (let i = 0; i < (await others.count()); i++) {
        const box = others.nth(i);
        if ((await box.getAttribute("aria-label")) !== (await pick.getAttribute("aria-label")) && (await box.isChecked())) await box.uncheck();
    }
    if (!(await pick.isChecked())) await pick.check();
    await page.getByRole("spinbutton", { name: new RegExp(`^Số tiền thu ${line}`) }).fill(String(amount));
    await page.getByRole("button", { name: /^Thanh toán / }).click();
    const review = page.getByRole("dialog", { name: "Kiểm tra phiếu thu" });
    await review.getByRole("button", { name: "Xác nhận đã nhận tiền mặt" }).click();
    await expect(page.getByText(/^Đã lập phiếu /).first()).toBeVisible();
    const receipt = page.getByRole("dialog", { name: /^Phiếu thu / });
    await receipt.locator(".modal-actions").getByRole("button", { name: "Đóng", exact: true }).click();
    await expect(receipt).toBeHidden();
};
