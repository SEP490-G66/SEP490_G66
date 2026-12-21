using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OZE.Application.Interfaces;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;

namespace OZE.Persistence
{
    public static class PersistenceServiceRegistration
    {
        public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection");

            services.AddDbContext<AppIdentityDbContext>(options =>
                options.UseSqlServer(connectionString));

            services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
            {
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 6;
                // Email is optional for patients (FR 1.1); uniqueness is kept by the filtered unique index on NormalizedEmail.
                options.User.RequireUniqueEmail = false;
                options.SignIn.RequireConfirmedEmail = false; // set true if email confirmation is enforced
                // BR-101: five failed attempts lock the account for 15 minutes.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppIdentityDbContext>()
            .AddDefaultTokenProviders();

            services.AddScoped<IUserRefreshTokenRepository, UserRefreshTokenRepository>();
            services.AddScoped<IServiceRepository, ServiceRepository>();
            services.AddScoped<INotificationRepository, NotificationRepository>();
            services.AddScoped<IRoomRepository, RoomRepository>();
            services.AddScoped<ICatalogRepository, CatalogRepository>();
            services.AddScoped<IRegistrationRepository, RegistrationRepository>();
            services.AddScoped<IPatientRepository, PatientRepository>();
            services.AddScoped<IHomeRepository, HomeRepository>();
            services.AddScoped<IStaffRepository, StaffRepository>();
            services.AddScoped<IPatientAccountRepository, PatientAccountRepository>();
            services.AddScoped<IRoleRepository, RoleRepository>();
            services.AddScoped<IWorkShiftRepository, WorkShiftRepository>();
            services.AddScoped<ITreatmentPlanRepository, TreatmentPlanRepository>();
            services.AddScoped<IAppointmentRepository, AppointmentRepository>();
            services.AddScoped<IMedicalRecordRepository, MedicalRecordRepository>();
            services.AddScoped<IImagingRequestRepository, ImagingRequestRepository>();
            services.AddScoped<IDocumentRequestRepository, DocumentRequestRepository>();
            services.AddScoped<IAppointmentChangeRequestRepository, AppointmentChangeRequestRepository>();
            services.AddScoped<IImagingCaptureRepository, ImagingCaptureRepository>();
            services.AddScoped<IExaminationRepository, ExaminationRepository>();
            services.AddScoped<IAuditLogRepository, AuditLogRepository>();
            services.AddScoped<ISystemConfigurationRepository, SystemConfigurationRepository>();
            services.AddScoped<IQueueRepository, QueueRepository>();
            services.AddScoped<IMinorSurgeryRepository, MinorSurgeryRepository>();
            services.AddScoped<IInvoiceRepository, InvoiceRepository>();
            services.AddScoped<IPaymentRepository, PaymentRepository>();
            services.AddScoped<IRefundRepository, RefundRepository>();
            services.AddScoped<IInvoiceReportRepository, InvoiceReportRepository>();
            services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
            services.AddScoped<ICashSessionRepository, CashSessionRepository>();
            services.AddScoped<ICashierRepository, CashierRepository>();
            services.AddScoped<ICareRepository, CareRepository>();

            return services;
        }
    }
}
