using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;

namespace OZE.Persistence.Seed
{
    public static class DatabaseSeeder
    {
        public static async Task SeedAsync(IServiceProvider serviceProvider, bool seedSampleData = false)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseSeeder");
            var roleManager = serviceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // 1. Seed Roles (normally already inserted by the InitialCreate migration)
            string[] roles =
            {
                RoleConstants.PatientRole,
                RoleConstants.DoctorRole,
                RoleConstants.ReceptionistRole,
                RoleConstants.DentalImagingTechnicianRole,
                RoleConstants.ClinicManagerRole
            };
            foreach (var role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new ApplicationRole(role) { CreatedAt = ClinicClock.UtcNow });
                    logger.LogInformation("Role '{Role}' created successfully.", role);
                }
            }

            // The test data of DemoPatientSeeder replaces the sample patients and keeps one clinic manager
            var configuration = serviceProvider.GetService<IConfiguration>();
            var demoData = bool.TryParse(configuration?[DemoPatientSeeder.EnabledConfigKey], out var enabled) && enabled;

            // 2. Seed Default Clinic Manager account (each user has exactly one role), only while the clinic has no manager
            var adminEmail = "admin@oze.com";
            var existingAdmin = await userManager.FindByEmailAsync(adminEmail);
            var hasManager = (await userManager.GetUsersInRoleAsync(RoleConstants.ClinicManagerRole)).Count > 0;
            if (existingAdmin == null && !hasManager)
            {
                var adminUser = new ApplicationUser
                {
                    UserName = adminEmail,
                    Email = adminEmail,
                    EmailConfirmed = true,
                    StaffProfile = new StaffProfile
                    {
                        FullName = "System Administrator"
                    }
                };

                var createResult = await userManager.CreateAsync(adminUser, "Admin@123456");
                if (createResult.Succeeded)
                {
                    await userManager.AddToRoleAsync(adminUser, RoleConstants.ClinicManagerRole);
                    logger.LogInformation("Default Clinic Manager user '{AdminEmail}' created successfully.", adminEmail);
                }
                else
                {
                    var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                    logger.LogError("Failed to create default Clinic Manager user: {Errors}", errors);
                }
            }

            // 3. Sample data (Development only), built from the FE mock data so every screen shows the same clinic
            if (seedSampleData)
            {
                await SampleDataSeeder.SeedAsync(serviceProvider, addTestShifts: !demoData);
                // Sample patients are written with fixed codes: new codes continue after the highest one
                await PatientCodeSequence.SyncAsync(serviceProvider.GetRequiredService<AppIdentityDbContext>());
                if (!demoData)
                {
                    // TEMPORARY: patients BNTN01..09 with plans, visits and receipts for the cashier pages
                    await CashierDemoSeeder.SeedAsync(serviceProvider);
                    // TEMPORARY: patients BNCC01..06 with a confirmed visit today, to test the imaging flow from check-in
                    await ImagingFlowDemoSeeder.SeedAsync(serviceProvider);
                }
            }

            // 4. Imaging services the doctor orders (any environment; only the ones not there yet)
            await ImagingServiceSeeder.SeedAsync(serviceProvider);

            // 4b. Procedure price list of the treatment sessions (any environment; only while the list is empty)
            await ProcedureCatalogSeeder.SeedAsync(serviceProvider);

            // 5. Demo data for the patient account set in DemoPatient:Email (any environment; nothing when it is empty)
            await PatientAccountDemoSeeder.SeedAsync(serviceProvider);

            // 6. 30 made-up patients with their visit history (any environment; only when DemoPatients:Enabled is true, once)
            await DemoPatientSeeder.SeedAsync(serviceProvider);
        }
    }
}
