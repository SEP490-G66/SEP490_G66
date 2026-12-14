using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    // The clinic hotline becomes a setting the clinic manager changes on the System Settings page
    // (it was written in the frontend code). The number is the one the website showed.
    public partial class AddClinicHotlineConfig : Migration
    {
        private const string AddHotline = @"
IF NOT EXISTS (SELECT 1 FROM [SystemConfigurations] WHERE [ConfigKey] = 'Clinic.Hotline')
INSERT INTO [SystemConfigurations] ([ConfigKey], [ConfigValue], [DataType], [Description])
VALUES ('Clinic.Hotline', '0866 866 010', 'String', N'Số hotline của phòng khám, hiện trên website và trang của bệnh nhân');";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AddHotline);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [SystemConfigurations] WHERE [ConfigKey] = 'Clinic.Hotline';");
        }
    }
}
