import { lazy, Suspense } from "react";
import { BrowserRouter, Navigate, Routes, Route } from "react-router-dom";
import PageFallback from "../components/ui/PageFallback";
import AppLayout from "../layouts/AppLayout";
import MainLayout from "../layouts/MainLayout";
import GlobalErrorListener from "../components/error/GlobalErrorListener";
import useSession from "../hooks/useSession";
import { ROUTES, ROLE_ROUTES, getErrorRoute } from "../utils/routes";
import RequireRole from "./RequireRole";

// Each page is its own chunk, loaded when first opened, so the first load downloads only the page shown.
const ForgotPasswordPage = lazy(() => import("../pages/common/ForgotPasswordPage"));
const HomePage = lazy(() => import("../pages/common/homepage/HomePage"));
const Register = lazy(() => import("../pages/common/Register"));
const ResetPasswordPage = lazy(() => import("../pages/common/ResetPasswordPage"));
const SignInPage = lazy(() => import("../pages/common/SignInPage"));
const VerifyOtpPage = lazy(() => import("../pages/common/VerifyOtpPage"));
const ConfirmEmailPage = lazy(() => import("../pages/common/ConfirmEmailPage"));
const AboutUs = lazy(() => import("../pages/common/homepage/AboutUs"));
const ContactPage = lazy(() => import("../pages/common/ContactPage"));
const PrivacyPolicyPage = lazy(() => import("../pages/common/PrivacyPolicyPage"));
const TermsOfUsePage = lazy(() => import("../pages/common/TermsOfUsePage"));
const ServiceDetail = lazy(() => import("../pages/common/ServiceDetail"));
const ArticleDetail = lazy(() => import("../pages/common/ArticleDetail"));
const ServiceList = lazy(() => import("../pages/common/ServiceList"));
const DoctorList = lazy(() => import("../pages/common/DoctorList"));
const SearchResults = lazy(() => import("../pages/common/SearchResults"));
const GuestBookAppointment = lazy(() => import("../pages/common/GuestBookAppointment"));
const DashboardPage = lazy(() => import("../pages/common/DashboardPage"));
const ProfilePage = lazy(() => import("../pages/common/ProfilePage"));
const ChangePasswordPage = lazy(() => import("../pages/common/ChangePasswordPage"));
const ComingSoonPage = lazy(() => import("../pages/common/ComingSoonPage"));
const ReceptionCheckIn = lazy(() => import("../pages/receptionist/ReceptionCheckIn"));
const ReceptionInvoices = lazy(() => import("../pages/receptionist/ReceptionInvoices"));
const ReceptionDebts = lazy(() => import("../pages/receptionist/ReceptionDebts"));
const ReceptionRefunds = lazy(() => import("../pages/receptionist/ReceptionRefunds"));
const ReceptionReconciliation = lazy(() => import("../pages/receptionist/ReceptionReconciliation"));
const ReceptionPatients = lazy(() => import("../pages/receptionist/ReceptionPatients"));
const ReceptionSchedule = lazy(() => import("../pages/receptionist/ReceptionSchedule"));
const ReceptionPatientDetail = lazy(() => import("../pages/receptionist/ReceptionPatientDetail"));
const ReceptionPatientForm = lazy(() => import("../pages/receptionist/ReceptionPatientForm"));
const DailyReconciliation = lazy(() => import("../pages/admin/DailyReconciliation"));
const ReceptionConfirm = lazy(() => import("../pages/receptionist/ReceptionConfirm"));
const ReceptionFollowUps = lazy(() => import("../pages/receptionist/ReceptionFollowUps"));
const ReceptionChangeRequests = lazy(() => import("../pages/receptionist/ReceptionChangeRequests"));
const ReceptionQueue = lazy(() => import("../pages/receptionist/ReceptionQueue"));
const CashHandover = lazy(() => import("../pages/receptionist/CashHandover"));
const CashHandoverDetail = lazy(() => import("../pages/receptionist/CashHandoverDetail"));
const CashierPayments = lazy(() => import("../pages/receptionist/CashierPayments"));
const CashierPos = lazy(() => import("../pages/receptionist/CashierPos"));
const CashierReceipts = lazy(() => import("../pages/receptionist/CashierReceipts"));
const WorkSchedule = lazy(() => import("../pages/common/WorkSchedule"));
const MyAppointments = lazy(() => import("../pages/patient/MyAppointments"));
const AppointmentDetail = lazy(() => import("../pages/patient/AppointmentDetail"));
const MedicalHistory = lazy(() => import("../pages/patient/MedicalHistory"));
const VisitDetail = lazy(() => import("../pages/patient/VisitDetail"));
const TreatmentPlans = lazy(() => import("../pages/patient/TreatmentPlans"));
const TreatmentPlanDetail = lazy(() => import("../pages/patient/TreatmentPlanDetail"));
const PatientDocuments = lazy(() => import("../pages/patient/PatientDocuments"));
const BookAppointment = lazy(() => import("../pages/patient/BookAppointment"));
const Dependents = lazy(() => import("../pages/patient/Dependents"));
const InstallmentDetail = lazy(() => import("../pages/patient/InstallmentDetail"));
const InvoiceDetailPage = lazy(() => import("../pages/patient/InvoiceDetailPage"));
const PaymentHistory = lazy(() => import("../pages/patient/PaymentHistory"));
const RefundRequests = lazy(() => import("../pages/patient/RefundRequests"));
const AuditLogManagement = lazy(() => import("../pages/admin/AuditLogManagement"));
const DebtManagement = lazy(() => import("../pages/admin/DebtManagement"));
const LeaveRequestManagement = lazy(() => import("../pages/admin/LeaveRequestManagement"));
const RefundRequestManagement = lazy(() => import("../pages/admin/RefundRequestManagement"));
const RoomDetail = lazy(() => import("../pages/admin/RoomDetail"));
const RoomManagement = lazy(() => import("../pages/admin/RoomManagement"));
const Icd10Management = lazy(() => import("../pages/admin/CatalogManagement").then((m) => ({ default: m.Icd10Management })));
const ProcedureCatalogManagement = lazy(() => import("../pages/admin/CatalogManagement").then((m) => ({ default: m.ProcedureCatalogManagement })));
const ServiceManagement = lazy(() => import("../pages/admin/ServiceManagement"));
const StaffManagement = lazy(() => import("../pages/admin/StaffManagement"));
const WorkShiftManagement = lazy(() => import("../pages/admin/WorkShiftManagement"));
const SystemSettings = lazy(() => import("../pages/admin/SystemSettings"));
const DoctorPatientRecordPage = lazy(() => import("../pages/doctor/DoctorPatientRecordPage"));
const DoctorPatientsPage = lazy(() => import("../pages/doctor/DoctorPatientsPage"));
const DoctorQueuePage = lazy(() => import("../pages/doctor/DoctorQueuePage"));
const DoctorStopRequestsPage = lazy(() => import("../pages/doctor/DoctorStopRequestsPage"));
const ExaminationPage = lazy(() => import("../pages/doctor/examination/ExaminationPage"));
const ImagingReviewPage = lazy(() => import("../pages/doctor/ImagingReviewPage"));
const ImagingCapturePage = lazy(() => import("../pages/imagingTechnician/ImagingCapturePage"));
const ImagingHistoryPage = lazy(() => import("../pages/imagingTechnician/ImagingHistoryPage"));
const GlobalException = lazy(() => import("../pages/globalException/GlobalException"));

// Placeholder for pages not built yet. Error pages never render inside a layout, so it goes to /error/404.
const NOT_FOUND = <Navigate to={getErrorRoute(404)} replace />;

const routes = [
    {
        path: ROUTES.HOME,
        element: <HomePage />
    },
    {
        path: ROUTES.SIGN_IN,
        element: <SignInPage />
    },
    {
        path: ROUTES.REGISTER,
        element: <Register />
    },
    {
        path: ROUTES.ABOUT_US,
        element: <AboutUs />
    },
    {
        path: ROUTES.CONTACT,
        element: <ContactPage />
    },
    {
        path: ROUTES.PRIVACY_POLICY,
        element: <PrivacyPolicyPage />
    },
    {
        path: ROUTES.TERMS_OF_USE,
        element: <TermsOfUsePage />
    },
    {
        path: ROUTES.SERVICES,
        element: <ServiceList />
    },
    {
        path: ROUTES.DOCTORS,
        element: <DoctorList />
    },
    {
        path: ROUTES.SEARCH,
        element: <SearchResults />
    },
    {
        path: ROUTES.SERVICE_DETAIL,
        element: <ServiceDetail />
    },
    {
        path: ROUTES.ARTICLE_DETAIL,
        element: <ArticleDetail />
    },
    {
        path: ROUTES.FORGOT_PASSWORD,
        element: <ForgotPasswordPage />
    },
    {
        path: ROUTES.VERIFY_OTP,
        element: <VerifyOtpPage />
    },
    {
        path: ROUTES.CONFIRM_EMAIL,
        element: <ConfirmEmailPage />
    },
    {
        path: ROUTES.RESET_PASSWORD,
        element: <ResetPasswordPage />
    }
]

// Error pages are full screen, outside any layout.
const errorRoutes = [
    {
        path: ROUTES.ERROR,
        element: <GlobalException />
    },
    {
        path: "*",
        element: <GlobalException code={404} />
    }
]

const sessionRoutes = [
    {
        path: ROUTES.BOOK_APPOINTMENT,
        element: <GuestBookAppointment />
    }
]

const sharedRoutes = [
    {
        path: ROUTES.DASHBOARD,
        element: <DashboardPage />
    },
    {
        path: ROUTES.PROFILE,
        element: <ProfilePage />
    },
    {
        path: ROUTES.PROFILE_VERIFY_OTP,
        element: <VerifyOtpPage />
    },
    {
        path: ROUTES.CHANGE_PASSWORD,
        element: <ChangePasswordPage />
    }
]

// Role pages (ROLE_ROUTES) that are built so far.
const ROLE_PAGES = {
    // Receptionist sidebar pages open the counter workspace on the matching tab
    [ROUTES.RECEPTION_APPOINTMENTS]: <ReceptionConfirm />,
    [ROUTES.RECEPTION_CHECK_IN]: <ReceptionCheckIn />,
    [ROUTES.RECEPTION_SCHEDULE]: <ReceptionSchedule />,
    [ROUTES.RECEPTION_INVOICES]: <Navigate to={ROUTES.RECEPTION_PAYMENTS} replace />,
    [ROUTES.RECEPTION_QUEUE]: <ReceptionQueue />,
    [ROUTES.RECEPTION_FOLLOW_UPS]: <ReceptionFollowUps />,
    [ROUTES.RECEPTION_CHANGE_REQUESTS]: <ReceptionChangeRequests />,
    [ROUTES.RECEPTION_DEBTS]: <ReceptionDebts />,
    [ROUTES.RECEPTION_INVOICE_LIST]: <ReceptionInvoices />,
    [ROUTES.RECEPTION_REFUNDS]: <ReceptionRefunds />,
    [ROUTES.RECEPTION_RECONCILIATION]: <ReceptionReconciliation />,
    [ROUTES.RECEPTION_PAYMENTS]: (
        <Routes>
            <Route index element={<CashierPayments />} />
            <Route path=":patientId" element={<CashierPos />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.RECEPTION_PERIODS]: <Navigate to={ROUTES.RECEPTION_PAYMENTS} replace />,
    [ROUTES.RECEPTION_COLLECT]: <Navigate to={ROUTES.RECEPTION_PAYMENTS} replace />,
    [ROUTES.RECEPTION_RECEIPTS]: <CashierReceipts />,
    [ROUTES.RECEPTION_PATIENTS]: (
        <Routes>
            <Route index element={<ReceptionPatients />} />
            <Route path="new" element={<ReceptionPatientForm />} />
            <Route path=":patientId" element={<ReceptionPatientDetail />} />
            <Route path=":patientId/edit" element={<ReceptionPatientForm />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.RECEPTION_CASH_HANDOVER]: (
        <Routes>
            <Route index element={<CashHandover />} />
            <Route path=":sessionId" element={<CashHandoverDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.WORK_SCHEDULE]: <WorkSchedule />,
    [ROUTES.APPOINTMENTS]: (
        <Routes>
            <Route index element={<MyAppointments />} />
            <Route path=":appointmentId" element={<AppointmentDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.BOOK_APPOINTMENT]: (
        <Routes>
            <Route index element={<BookAppointment />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.MEDICAL_RECORD]: (
        <Routes>
            <Route index element={<MedicalHistory />} />
            <Route path=":examinationId" element={<VisitDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.TREATMENT_PLANS]: (
        <Routes>
            <Route index element={<TreatmentPlans />} />
            <Route path=":planId" element={<TreatmentPlanDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.DOCUMENTS]: <PatientDocuments />,
    [ROUTES.DEPENDENTS]: <Dependents />,
    // Plans paid in instalments now live in the "Trả theo đợt" tab of Lịch sử thanh toán; the detail keeps this path.
    [ROUTES.PAYMENT_DEBTS]: (
        <Routes>
            <Route index element={<Navigate to={`${ROUTES.PAYMENT_HISTORY}?tab=installments`} replace />} />
            <Route path=":debtId" element={<InstallmentDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.PAYMENT_HISTORY]: (
        <Routes>
            <Route index element={<PaymentHistory />} />
            <Route path=":invoiceId" element={<InvoiceDetailPage />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.REFUND_REQUESTS]: (
        <Routes>
            <Route index element={<RefundRequests />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.DOCTOR_QUEUE]: <DoctorQueuePage />,
    [ROUTES.DOCTOR_PATIENTS]: (
        <Routes>
            <Route index element={<DoctorPatientsPage />} />
            <Route path=":patientId" element={<DoctorPatientRecordPage />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.DOCTOR_EXAMINATION]: <ExaminationPage />,
    [ROUTES.DOCTOR_IMAGING_REVIEWS]: <ImagingReviewPage />,
    [ROUTES.DOCTOR_STOP_REQUESTS]: <DoctorStopRequestsPage />,
    [ROUTES.TECHNICIAN_IMAGING_REQUESTS]: <ImagingCapturePage />,
    [ROUTES.TECHNICIAN_IMAGING_RESULTS]: <ImagingHistoryPage />,
    [ROUTES.ADMIN_ROOMS]: (
        <Routes>
            <Route index element={<RoomManagement />} />
            <Route path=":roomId" element={<RoomDetail />} />
            <Route path="*" element={NOT_FOUND} />
        </Routes>
    ),
    [ROUTES.ADMIN_SERVICES]: <ServiceManagement />,
    [ROUTES.ADMIN_ICD10]: <Icd10Management />,
    [ROUTES.ADMIN_PROCEDURES]: <ProcedureCatalogManagement />,
    [ROUTES.ADMIN_STAFF]: <StaffManagement />,
    [ROUTES.ADMIN_WORK_SHIFTS]: <WorkShiftManagement />,
    [ROUTES.ADMIN_SETTINGS]: <SystemSettings />,
    [ROUTES.ADMIN_SYSTEM_LOGS]: <AuditLogManagement />,
    [ROUTES.ADMIN_LEAVE_REQUESTS]: <LeaveRequestManagement />,
    [ROUTES.ADMIN_REFUNDS]: <RefundRequestManagement />,
    // Real debts from the API; the manager sees them without the receptionist's reminder and payment buttons
    [ROUTES.ADMIN_DEBTS]: <DebtManagement />,
    [ROUTES.ADMIN_RECONCILIATION]: <DailyReconciliation />
}

// Titles of the sidebar pages not built yet (same labels as the sidebar); they show ComingSoonPage inside the layout.
const COMING_SOON_TITLES = {
    [ROUTES.APPOINTMENTS]: "Lịch hẹn sắp tới",
    [ROUTES.DOCTOR_APPOINTMENTS]: "Lịch hẹn khám",
    [ROUTES.DOCTOR_TREATMENT_PLANS]: "Kế hoạch điều trị",
    [ROUTES.DOCTOR_IMAGING_REQUESTS]: "Yêu cầu chụp phim",
    [ROUTES.ADMIN_ROLES]: "Vai trò",
}

const getRolePage = (path) =>
    ROLE_PAGES[path] ?? (COMING_SOON_TITLES[path] ? <ComingSoonPage title={COMING_SOON_TITLES[path]} /> : NOT_FOUND)

const toRoleRoutes = (paths) => paths.map((path) => ({ path: `${path}/*`, element: getRolePage(path) }))

const renderRoutes = (list) =>
    list.map((route) => (
        <Route
            key={route.path}
            path={route.path}
            element={route.element}
        />
    ));

function AppRoutes() {
    const { token } = useSession();

    return (
        <BrowserRouter useTransitions={false}>
            <GlobalErrorListener />
            <Suspense fallback={<PageFallback />}>
            <Routes>
                <Route element={<MainLayout />}>
                    {renderRoutes(routes)}
                    {!token && renderRoutes(sessionRoutes)}
                </Route>
                <Route element={<RequireRole />}>
                    <Route element={<AppLayout />}>
                        {renderRoutes(sharedRoutes)}
                        {ROLE_ROUTES.map(({ roles, paths }) => (
                            <Route key={roles.join()} element={<RequireRole roles={roles} />}>
                                {renderRoutes(toRoleRoutes(paths))}
                            </Route>
                        ))}
                    </Route>
                </Route>
                {renderRoutes(errorRoutes)}
            </Routes>
            </Suspense>
        </BrowserRouter>
    );
}

export default AppRoutes;
