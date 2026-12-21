using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.Application
{
    public static class ApplicationServiceRegistration
    {
        public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
        {
            // Configure Options
            services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));
            services.Configure<GoogleAuthSettings>(configuration.GetSection("GoogleAuth"));
            services.Configure<AuthMessageSenderOptions>(configuration.GetSection("AuthMessageSenderOptions"));
            services.Configure<AuthSmsSenderOptions>(configuration.GetSection("AuthSmsSenderOptions"));
            services.Configure<RegisterOtpSettings>(configuration.GetSection("RegisterOtpSettings"));
            services.Configure<FollowUpReminderSettings>(configuration.GetSection("FollowUpReminderSettings"));

            services.AddMemoryCache();

            // Shared cache for OTP sessions, OTP send counts, signed-out tokens and the active service list.
            // Redis when ConnectionStrings:Redis is set (survives a restart); the server's memory otherwise,
            // so a machine without Redis still runs.
            var redisConnection = configuration.GetConnectionString("Redis");
            if (!string.IsNullOrWhiteSpace(redisConnection))
            {
                services.AddStackExchangeRedisCache(options =>
                {
                    options.Configuration = redisConnection;
                    options.InstanceName = "oze:";
                });
            }
            else
            {
                services.AddDistributedMemoryCache();
            }
            services.AddAutoMapper(typeof(OZE.Application.MappingProfiles.BaseMappingObject).Assembly);

            // Register Services
            services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
            services.AddHttpClient<IGoogleIdTokenValidator, GoogleIdTokenValidator>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddSingleton<IOtpSendLimiter, OtpSendLimiter>();
            services.AddSingleton<IAccessTokenRevocationStore, AccessTokenRevocationStore>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IClinicServiceService, ClinicServiceService>();
            services.AddScoped<IRoomService, RoomService>();
            services.AddScoped<ICatalogService, CatalogService>();
            services.AddScoped<IStaffService, StaffService>();
            services.AddScoped<IPatientAccountService, PatientAccountService>();
            services.AddScoped<IRoleService, RoleService>();
            services.AddScoped<IEmailSender, EmailSender>();
            services.AddScoped<IHomeService, HomeService>();
            services.AddHttpClient<ISmsSender, SmsSender>(client =>
            {
                client.BaseAddress = new Uri("https://rest.esms.vn/");
            });
            services.AddScoped<IWorkShipService, WorkShiftService>();
            services.AddScoped<ITreatmentPlanService, TreatmentPlanService>();
            services.AddSingleton<IPendingRegistrationStore, PendingRegistrationStore>();
            services.AddSingleton<IPendingProfileUpdateStore, PendingProfileUpdateStore>();
            services.AddSingleton<IPasswordResetStore, PasswordResetStore>();
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<IAppointmentService, AppointmentService>();
            services.AddScoped<IPatientService, PatientService>();
            services.AddScoped<IDependentService, DependentService>();
            services.AddScoped<IDoctorScheduleService, DoctorScheduleService>();
            services.AddScoped<IShiftAbsenceService, ShiftAbsenceService>();
            services.AddScoped<IMedicalRecordService, MedicalRecordService>();
            services.AddScoped<IImagingRequestService, ImagingRequestService>();
            services.AddScoped<IDocumentRequestService, DocumentRequestService>();
            services.AddScoped<IAppointmentChangeRequestService, AppointmentChangeRequestService>();
            services.AddScoped<IProvidedDocumentService, ProvidedDocumentService>();
            services.AddScoped<IImagingCaptureService, ImagingCaptureService>();
            services.AddScoped<IImagingDicomService, ImagingDicomService>();
            services.AddSingleton<IImagingConsoleService, ImagingConsoleService>();
            services.AddSingleton<IDicomReader, DicomReader>();
            services.AddScoped<IImagingHistoryService, ImagingHistoryService>();
            services.AddScoped<IImagingReviewService, ImagingReviewService>();
            services.AddScoped<IDoctorRoomService, DoctorRoomService>();
            services.AddScoped<IMinorSurgeryService, MinorSurgeryService>();
            services.AddSingleton<IImagingFileStore, LocalImagingFileStore>();
            // X-ray simulator: XRaySimulator:BaseUrl and XRaySimulator:ApiKey; a development machine falls back to the simulator's own defaults
            services.AddHttpClient<ISimulatorClient, SimulatorClient>((provider, client) =>
            {
                var isDevelopment = provider.GetRequiredService<IHostEnvironment>().IsDevelopment();
                var baseUrl = configuration[ImagingCaptureConstants.BaseUrlConfigKey];
                if (string.IsNullOrWhiteSpace(baseUrl))
                {
                    baseUrl = ImagingCaptureConstants.DevelopmentBaseUrl;
                }

                var apiKey = configuration[ImagingCaptureConstants.ApiKeyConfigKey];
                if (string.IsNullOrWhiteSpace(apiKey) && isDevelopment)
                {
                    apiKey = ImagingCaptureConstants.DevelopmentApiKey;
                }

                client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
                }

                var timeout = int.TryParse(configuration[ImagingCaptureConstants.TimeoutSecondsConfigKey], out var seconds) && seconds > 0
                    ? seconds
                    : ImagingCaptureConstants.DefaultTimeoutSeconds;
                client.Timeout = TimeSpan.FromSeconds(timeout);
            });
            services.AddScoped<IExaminationService, ExaminationService>();
            services.AddScoped<IQueueService, QueueService>();
            services.AddScoped<IInvoiceService, InvoiceService>();
            services.AddScoped<IPatientBillingService, PatientBillingService>();
            services.AddScoped<IPaymentService, PaymentService>();
            services.AddScoped<IRefundService, RefundService>();
            services.AddScoped<IInvoiceReportService, InvoiceReportService>();
            services.AddScoped<IScheduleViewService, ScheduleViewService>();
            services.AddScoped<ILeaveRequestService, LeaveRequestService>();
            services.AddScoped<ICashSessionService, CashSessionService>();
            services.AddScoped<ICashierService, CashierService>();
            services.AddScoped<ISePayService, SePayService>();
            services.AddScoped<IFollowUpCareService, FollowUpCareService>();
            services.AddScoped<IDebtService, DebtService>();
            services.AddScoped<IReconciliationService, ReconciliationService>();
            // The audit log reads the signed-in user, IP address and browser from the current request
            services.AddHttpContextAccessor();
            services.AddScoped<IAuditLogService, AuditLogService>();
            services.AddScoped<IAuditLogQueryService, AuditLogQueryService>();
            services.AddScoped<ISystemConfigurationService, SystemConfigurationService>();
            services.AddScoped<IClinicClockService, ClinicClockService>();
            services.AddHostedService<OZE.Application.BackgroundServices.FollowUpReminderBackgroundService>();
            services.AddHostedService<OZE.Application.BackgroundServices.AppointmentReminderBackgroundService>();
            services.AddHostedService<OZE.Application.BackgroundServices.PendingExpiryBackgroundService>();
            services.AddHostedService<OZE.Application.BackgroundServices.EndOfDayBackgroundService>();
            services.AddHostedService<OZE.Application.BackgroundServices.ShiftAbsenceBackgroundService>();
            return services;
        }
    }
}
