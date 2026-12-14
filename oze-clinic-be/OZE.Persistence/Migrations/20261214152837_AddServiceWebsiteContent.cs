using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceWebsiteContent : Migration
    {
        // The public website content of the services, moved from the FE file (publicServices.jsx) into the database so
        // the clinic manager sets it on the service form: shown or not, page address, menu order, longer text, benefits, steps
        private const string Content = @"
UPDATE Services SET ShowOnWebsite = 1, Slug = N'nieng-rang', WebsiteOrder = 1, WebsiteDetails = N'Niềng răng (chỉnh nha) dùng mắc cài hoặc khay trong suốt tạo lực nhẹ, liên tục để dịch chuyển răng dần về đúng vị trí. Phương pháp này cải thiện các tình trạng răng hô, móm, thưa, khấp khểnh và lệch khớp cắn. Trước khi điều trị, bác sĩ thăm khám, chụp phim và lập kế hoạch riêng cho từng khách hàng, kể cả thời gian dự kiến của liệu trình.', WebsiteBenefits = N'[{""icon"":""Smile"",""title"":""Nụ cười đều đẹp, tự tin"",""description"":""Răng thẳng hàng giúp nụ cười hài hòa, tự tin hơn khi giao tiếp.""},{""icon"":""Utensils"",""title"":""Cải thiện khớp cắn và ăn nhai"",""description"":""Hai hàm khớp đúng giúp ăn nhai hiệu quả, giảm áp lực lên khớp thái dương hàm.""},{""icon"":""ShieldCheck"",""title"":""Dễ vệ sinh răng miệng"",""description"":""Răng đều, ít kẽ hở giúp chải răng sạch hơn, hạn chế sâu răng và viêm nướu.""},{""icon"":""Sparkles"",""title"":""Khuôn mặt hài hòa"",""description"":""Với răng hô, móm, niềng răng góp phần cải thiện đường nét môi và khuôn mặt.""}]', WebsiteSteps = N'[{""icon"":""Stethoscope"",""title"":""Thăm khám và chụp phim""},{""icon"":""ClipboardList"",""title"":""Lấy dấu, lập kế hoạch điều trị""},{""icon"":""Wrench"",""title"":""Gắn mắc cài hoặc trao khay""},{""icon"":""CalendarCheck"",""title"":""Tái khám định kỳ""},{""icon"":""BadgeCheck"",""title"":""Tháo mắc cài, đeo hàm duy trì""}]' WHERE ServiceCode = N'DV006';
UPDATE Services SET ShowOnWebsite = 1, Slug = N'trong-rang-implant', WebsiteOrder = 2, WebsiteDetails = N'Trồng răng Implant thay thế chân răng đã mất bằng trụ Titanium đặt vào xương hàm, sau đó gắn răng sứ phía trên. Răng Implant đứng độc lập, không cần mài răng bên cạnh và giúp hạn chế tiêu xương hàm. Bác sĩ chụp phim, đánh giá xương hàm và tình trạng sức khỏe để chọn loại trụ và phương án phù hợp.', WebsiteBenefits = N'[{""icon"":""Utensils"",""title"":""Ăn nhai gần như răng thật"",""description"":""Trụ Implant bám chắc trong xương, ăn nhai thoải mái, không lo lung lay.""},{""icon"":""ShieldCheck"",""title"":""Hạn chế tiêu xương hàm"",""description"":""Trụ thay thế chân răng truyền lực nhai xuống xương, giữ khuôn mặt không bị hóp.""},{""icon"":""Gem"",""title"":""Không ảnh hưởng răng bên cạnh"",""description"":""Không cần mài răng kế bên như khi làm cầu răng sứ.""},{""icon"":""BadgeCheck"",""title"":""Bền lâu, có bảo hành"",""description"":""Chăm sóc đúng cách, răng Implant có thể sử dụng lâu dài.""}]', WebsiteSteps = N'[{""icon"":""ScanLine"",""title"":""Khám và chụp phim CT""},{""icon"":""ClipboardList"",""title"":""Lập kế hoạch cấy ghép""},{""icon"":""Syringe"",""title"":""Cấy trụ Implant""},{""icon"":""Activity"",""title"":""Chờ trụ tích hợp xương""},{""icon"":""Gem"",""title"":""Gắn răng sứ trên Implant""},{""icon"":""CalendarCheck"",""title"":""Tái khám định kỳ""}]' WHERE ServiceCode = N'DV005';
UPDATE Services SET ShowOnWebsite = 1, Slug = N'boc-rang-su-veneer', WebsiteOrder = 3, WebsiteDetails = N'Bọc răng sứ phủ một mão sứ lên răng thật, còn Veneer là mặt dán sứ mỏng gắn lên mặt ngoài răng. Hai phương pháp này giúp cải thiện màu sắc, hình dáng và khe thưa, đồng thời bảo vệ răng yếu hoặc vỡ lớn. Bác sĩ tư vấn chất liệu và màu sứ phù hợp, ưu tiên giữ lại tối đa mô răng thật.', WebsiteBenefits = N'[{""icon"":""Sparkles"",""title"":""Răng đều màu, đẹp tự nhiên"",""description"":""Che các vết ố, xỉn màu lâu năm mà tẩy trắng không cải thiện được.""},{""icon"":""Smile"",""title"":""Cải thiện hình dáng răng"",""description"":""Khắc phục răng mẻ, thưa, lệch nhẹ hoặc kích thước không đều.""},{""icon"":""ShieldCheck"",""title"":""Bảo vệ răng yếu"",""description"":""Mão sứ bao bọc và bảo vệ răng đã điều trị tủy hoặc vỡ lớn.""},{""icon"":""Utensils"",""title"":""Ăn nhai chắc chắn"",""description"":""Sứ có độ cứng cao, chịu được lực nhai hằng ngày.""}]', WebsiteSteps = N'[{""icon"":""Stethoscope"",""title"":""Thăm khám, tư vấn màu răng""},{""icon"":""Ruler"",""title"":""Chuẩn bị răng""},{""icon"":""Layers"",""title"":""Lấy dấu, gắn răng tạm""},{""icon"":""Gem"",""title"":""Thử và gắn răng sứ""},{""icon"":""CalendarCheck"",""title"":""Hướng dẫn chăm sóc, tái khám""}]' WHERE ServiceCode = N'DV012';
UPDATE Services SET ShowOnWebsite = 1, Slug = N'nho-rang-khon', WebsiteOrder = 4, WebsiteDetails = N'Răng khôn (răng số 8) thường mọc muộn và dễ mọc lệch, mọc kẹt hoặc ngầm trong xương, gây đau nhức, sưng viêm và ảnh hưởng răng bên cạnh. Bác sĩ chụp phim để đánh giá vị trí chân răng và dây thần kinh trước khi lên phương án nhổ. Các trường hợp khó được thực hiện bằng kỹ thuật phẫu thuật, có giảm đau.', WebsiteBenefits = N'[{""icon"":""HeartPulse"",""title"":""Hết đau nhức, sưng viêm"",""description"":""Loại bỏ nguyên nhân gây viêm lợi trùm và đau nhức tái đi tái lại.""},{""icon"":""ShieldCheck"",""title"":""Bảo vệ răng bên cạnh"",""description"":""Tránh răng khôn mọc lệch đẩy và gây sâu răng số 7.""},{""icon"":""Activity"",""title"":""Phòng biến chứng xương hàm"",""description"":""Hạn chế nguy cơ nang, viêm xương do răng mọc ngầm.""},{""icon"":""Brush"",""title"":""Dễ vệ sinh răng miệng"",""description"":""Không còn vùng khó chải sạch ở cuối cung hàm.""}]', WebsiteSteps = N'[{""icon"":""ScanLine"",""title"":""Khám và chụp phim""},{""icon"":""ClipboardList"",""title"":""Đánh giá, lên phương án""},{""icon"":""Syringe"",""title"":""Gây tê""},{""icon"":""Bandage"",""title"":""Nhổ răng, khâu vết thương""},{""icon"":""CalendarCheck"",""title"":""Hướng dẫn chăm sóc, cắt chỉ""}]' WHERE ServiceCode = N'DV004';
UPDATE Services SET ShowOnWebsite = 1, Slug = N'nha-khoa-tong-quat', WebsiteOrder = 5, WebsiteDetails = NULL, WebsiteBenefits = NULL, WebsiteSteps = NULL WHERE ServiceCode = N'DV024';
";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowOnWebsite",
                table: "Services",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "Services",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebsiteBenefits",
                table: "Services",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebsiteDetails",
                table: "Services",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WebsiteOrder",
                table: "Services",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebsiteSteps",
                table: "Services",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Services_Slug",
                table: "Services",
                column: "Slug",
                unique: true,
                filter: "[Slug] IS NOT NULL");

            migrationBuilder.Sql(Content);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Services_Slug",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "ShowOnWebsite",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "WebsiteBenefits",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "WebsiteDetails",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "WebsiteOrder",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "WebsiteSteps",
                table: "Services");
        }
    }
}
