using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProvisionalPatientAndConfirmCutoff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsProvisional",
                table: "Patients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM SystemConfigurations WHERE ConfigKey = N'Booking.ConfirmCutoffHours')
    INSERT INTO SystemConfigurations (ConfigKey, ConfigValue, DataType, Description)
    VALUES (N'Booking.ConfirmCutoffHours', N'1', N'Int', N'Lễ tân phải xác nhận lịch đặt online trước giờ khám ít nhất (giờ); quá hạn thì lịch tự hủy');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM SystemConfigurations WHERE ConfigKey = N'Booking.ConfirmCutoffHours';");

            migrationBuilder.DropColumn(
                name: "IsProvisional",
                table: "Patients");
        }
    }
}
