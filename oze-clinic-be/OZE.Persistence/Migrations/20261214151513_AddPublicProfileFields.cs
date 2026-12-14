using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicProfileFields : Migration
    {
        // What the public website shows, moved from the FE files into the database: the photo, introduction and
        // certificates of the doctors (by license number) and the picture of the services (by code).
        // Pictures are files of the website (oze-clinic-fe/public/images).
        private const string Profiles = @"
UPDATE StaffProfiles SET ImageUrl = N'/images/doctors/doctor-1.png', Introduction = N'BS. Trần Minh Khoa là bác sĩ Răng hàm mặt tại Nha khoa Oze, phụ trách thăm khám tổng quát, điều trị nội nha và tư vấn phục hình. Bác sĩ luôn giải thích rõ tình trạng răng miệng và các phương án điều trị để khách hàng an tâm lựa chọn.', Certificates = N'Tốt nghiệp Bác sĩ Răng hàm mặt' + NCHAR(10) + N'Chứng chỉ Nội nha và Phục hình răng sứ' + NCHAR(10) + N'Thường xuyên tham gia các hội thảo chuyên ngành Răng hàm mặt' WHERE LicenseNumber = N'001234/HNO-CCHN';
UPDATE StaffProfiles SET ImageUrl = N'/images/doctors/doctor-5.png', Introduction = N'BS. Lê Thu Hà là bác sĩ Răng hàm mặt tại Nha khoa Oze, có nhiều kinh nghiệm trong điều trị nha chu, cấy ghép Implant và bọc răng sứ. Bác sĩ chú trọng xây dựng phác đồ phù hợp với tình trạng và nhu cầu của từng khách hàng.', Certificates = N'Tốt nghiệp Bác sĩ Răng hàm mặt' + NCHAR(10) + N'Chứng chỉ Cấy ghép Implant nha khoa' + NCHAR(10) + N'Chứng chỉ Điều trị nha chu' WHERE LicenseNumber = N'002345/HNO-CCHN';
UPDATE StaffProfiles SET ImageUrl = N'/images/doctors/doctor-3.png', Introduction = N'BS. Ngô Văn Đức là bác sĩ Răng hàm mặt tại Nha khoa Oze, tập trung vào tiểu phẫu nhổ răng khôn và điều trị các bệnh lý răng miệng thường gặp. Bác sĩ luôn cẩn trọng trong từng bước thăm khám để quá trình điều trị nhẹ nhàng và an toàn.', Certificates = N'Tốt nghiệp Bác sĩ Răng hàm mặt' + NCHAR(10) + N'Chứng chỉ Phẫu thuật trong miệng' + NCHAR(10) + N'Liên tục cập nhật kỹ thuật và phương pháp điều trị mới' WHERE LicenseNumber = N'003456/HNO-CCHN';
UPDATE StaffProfiles SET ImageUrl = N'/images/doctors/doctor-2.png', Introduction = N'BS. Phan Ngọc Ánh là bác sĩ Răng hàm mặt tại Nha khoa Oze, theo đuổi lĩnh vực chỉnh nha và nha khoa thẩm mỹ. Bác sĩ luôn lắng nghe mong muốn của khách hàng để mang lại nụ cười hài hòa, tự nhiên.', Certificates = N'Tốt nghiệp Bác sĩ Răng hàm mặt' + NCHAR(10) + N'Chứng chỉ Chỉnh hình răng mặt' + NCHAR(10) + N'Chứng chỉ Nha khoa thẩm mỹ' WHERE LicenseNumber = N'004567/HNO-CCHN';
UPDATE StaffProfiles SET ImageUrl = N'/images/doctors/doctor-4.png', Introduction = N'BS. Đặng Quốc Huy là bác sĩ Răng hàm mặt tại Nha khoa Oze, có kinh nghiệm khám và điều trị răng miệng cho cả người lớn và trẻ em. Bác sĩ đề cao sự tận tâm, giúp khách hàng thoải mái trong suốt quá trình điều trị.', Certificates = N'Tốt nghiệp Bác sĩ Răng hàm mặt' + NCHAR(10) + N'Chứng chỉ Răng trẻ em' + NCHAR(10) + N'Thường xuyên tham gia các chương trình đào tạo chuyên ngành trong nước' WHERE LicenseNumber = N'005678/HNO-CCHN';
UPDATE Services SET ImageUrl = N'/images/services/oze_dich_vu_nieng_rang.png' WHERE ServiceCode = N'DV006';
UPDATE Services SET ImageUrl = N'/images/services/oze_dich_vu_implant.png' WHERE ServiceCode = N'DV005';
UPDATE Services SET ImageUrl = N'/images/services/oze_dich_vu_boc_su_veneer.png' WHERE ServiceCode = N'DV012';
UPDATE Services SET ImageUrl = N'/images/services/oze_dich_vu_nho_rang_khon.png' WHERE ServiceCode = N'DV004';
UPDATE Services SET ImageUrl = N'/images/services/oze_dich_vu_kham_tong_quat.png' WHERE ServiceCode = N'DV024';
";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Certificates",
                table: "StaffProfiles",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "StaffProfiles",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Introduction",
                table: "StaffProfiles",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "Services",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.Sql(Profiles);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Certificates",
                table: "StaffProfiles");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "StaffProfiles");

            migrationBuilder.DropColumn(
                name: "Introduction",
                table: "StaffProfiles");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "Services");
        }
    }
}
