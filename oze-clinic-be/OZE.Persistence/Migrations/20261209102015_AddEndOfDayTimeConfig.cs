using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEndOfDayTimeConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Time after which the visits of the day still open are closed (EndOfDayBackgroundService)
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM SystemConfigurations WHERE ConfigKey = N'Clinic.EndOfDayTime')
    INSERT INTO SystemConfigurations (ConfigKey, ConfigValue, DataType, Description)
    VALUES (N'Clinic.EndOfDayTime', N'21:00', N'String', N'Giờ chốt ngày: lịch còn mở được đánh dấu không đến hoặc tự hủy (HH:mm)');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM SystemConfigurations WHERE ConfigKey = N'Clinic.EndOfDayTime';");
        }
    }
}
