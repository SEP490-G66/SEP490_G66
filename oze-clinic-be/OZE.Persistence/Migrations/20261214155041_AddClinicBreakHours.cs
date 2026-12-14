using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClinicBreakHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Lunch break of the clinic: booking slots are offered only in 08:00–12:00 and 13:30–19:00
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [SystemConfigurations] WHERE [ConfigKey] = 'Clinic.BreakStartTime')
INSERT INTO [SystemConfigurations] ([ConfigKey], [ConfigValue], [DataType], [Description])
VALUES ('Clinic.BreakStartTime', '12:00', 'String', N'Bắt đầu nghỉ trưa: không nhận lịch hẹn (HH:mm)');
IF NOT EXISTS (SELECT 1 FROM [SystemConfigurations] WHERE [ConfigKey] = 'Clinic.BreakEndTime')
INSERT INTO [SystemConfigurations] ([ConfigKey], [ConfigValue], [DataType], [Description])
VALUES ('Clinic.BreakEndTime', '13:30', 'String', N'Hết nghỉ trưa (HH:mm)');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [SystemConfigurations] WHERE [ConfigKey] IN ('Clinic.BreakStartTime', 'Clinic.BreakEndTime');");
        }
    }
}
