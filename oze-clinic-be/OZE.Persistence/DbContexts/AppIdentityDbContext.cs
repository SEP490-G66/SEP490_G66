using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using OZE.Application.Helpers;
using OZE.Domain.Entities;
using OZE.Persistence.Configurations;

namespace OZE.Persistence.DbContexts
{
    public class AppIdentityDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>
    {
        public AppIdentityDbContext(DbContextOptions<AppIdentityDbContext> options) : base(options)
        {
        }

        // Identity & Auth
        public DbSet<UserRefreshToken> UserRefreshTokens => Set<UserRefreshToken>();

        // Staff & Patient
        public DbSet<StaffProfile> StaffProfiles => Set<StaffProfile>();
        public DbSet<Patient> Patients => Set<Patient>();
        public DbSet<PatientMedicalProfile> PatientMedicalProfiles => Set<PatientMedicalProfile>();
        public DbSet<PatientDocument> PatientDocuments => Set<PatientDocument>();
        public DbSet<DocumentRequest> DocumentRequests => Set<DocumentRequest>();
        public DbSet<AppointmentChangeRequest> AppointmentChangeRequests => Set<AppointmentChangeRequest>();

        // Schedule
        public DbSet<StaffSchedule> StaffSchedules => Set<StaffSchedule>();

        // Configuration
        public DbSet<Room> Rooms => Set<Room>();
        public DbSet<RoomUnit> RoomUnits => Set<RoomUnit>();
        public DbSet<ServiceVariant> ServiceVariants => Set<ServiceVariant>();
        public DbSet<Service> Services => Set<Service>();
        public DbSet<SystemConfiguration> SystemConfigurations => Set<SystemConfiguration>();

        // Patient Journey
        public DbSet<Appointment> Appointments => Set<Appointment>();
        public DbSet<AppointmentServiceItem> AppointmentServiceItems => Set<AppointmentServiceItem>();
        public DbSet<QueueEntry> QueueEntries => Set<QueueEntry>();

        // Clinical / EMR
        public DbSet<Examination> Examinations => Set<Examination>();
        public DbSet<DentalChartEntry> DentalChartEntries => Set<DentalChartEntry>();
        public DbSet<ExaminationToothFinding> ExaminationToothFindings => Set<ExaminationToothFinding>();
        public DbSet<ClinicalDiagnosis> ClinicalDiagnoses => Set<ClinicalDiagnosis>();
        public DbSet<ImagingRequest> ImagingRequests => Set<ImagingRequest>();
        public DbSet<ImagingResult> ImagingResults => Set<ImagingResult>();
        public DbSet<ImagingCapture> ImagingCaptures => Set<ImagingCapture>();
        public DbSet<TreatmentPlan> TreatmentPlans => Set<TreatmentPlan>();
        public DbSet<TreatmentPlanStage> TreatmentPlanStages => Set<TreatmentPlanStage>();
        public DbSet<TreatmentStageProcedure> TreatmentStageProcedures => Set<TreatmentStageProcedure>();
        public DbSet<ClinicalRecordAddendum> ClinicalRecordAddenda => Set<ClinicalRecordAddendum>();

        // Prescriptions
        public DbSet<Prescription> Prescriptions => Set<Prescription>();
        public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();

        // Billing & Finance
        public DbSet<Invoice> Invoices => Set<Invoice>();
        public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
        public DbSet<RefundAdjustmentRequest> RefundAdjustmentRequests => Set<RefundAdjustmentRequest>();
        public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
        public DbSet<InstallmentPeriod> InstallmentPeriods => Set<InstallmentPeriod>();
        public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
        public DbSet<CashSession> CashSessions => Set<CashSession>();
        public DbSet<CashExpense> CashExpenses => Set<CashExpense>();
        public DbSet<FollowUpContact> FollowUpContacts => Set<FollowUpContact>();
        public DbSet<PaymentReminder> PaymentReminders => Set<PaymentReminder>();
        public DbSet<DailyReconciliation> DailyReconciliations => Set<DailyReconciliation>();
        public DbSet<ConsultationRequest> ConsultationRequests => Set<ConsultationRequest>();

        // Communication & Audit
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            // Indexes are declared explicitly in the entity configurations to match the database design.
            configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            IdentityConfiguration.Configure(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(AppIdentityDbContext).Assembly);
            // Running number of patient codes (PatientCodeHelper)
            builder.HasSequence<long>(PatientCodeHelper.SequenceName);
        }
    }
}
