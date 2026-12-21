using System.Text.Json;

namespace OZE.Persistence.Seed
{
    // Sample treatment templates (Services.SessionTemplate / ServiceVariants.SessionTemplate), by service or variant code:
    // the sessions a clinic usually goes through and the amount collected in each, adding up to the price. Written by the
    // AddServiceHasVariants migration for the services already there, and by SampleDataSeeder for the ones it creates;
    // from then on the manager changes them on the service screen. X-ray services and archived ones have none.
    public static class ServiceSessionTemplateSeed
    {
        private record Step(string Content, decimal Amount);

        private static Step[] Steps(params (string Content, decimal Amount)[] steps) => steps.Select(s => new Step(s.Content, s.Amount)).ToArray();

        // A crown or veneer: prepared and moulded (the deposit), tried in, then fitted
        private static Step[] Crown(decimal price, string first = "Khám, mài cùi, lấy dấu, gắn răng tạm (đặt cọc)", string second = "Thử sườn, thử màu răng sứ", string last = "Gắn răng sứ, chỉnh khớp cắn")
        {
            var deposit = Math.Round(price * 0.3m / 1000) * 1000;
            return Steps((first, deposit), (second, 0), (last, price - deposit));
        }

        private static readonly Dictionary<string, Step[]> Templates = new()
        {
            // Services without variants
            ["DV001"] = Steps(("Khám, tư vấn, lập kế hoạch điều trị", 150000)),
            ["DV004"] = Steps(("Gây tê, nhổ răng khôn, khâu vết nhổ", 1500000), ("Cắt chỉ, kiểm tra lành thương", 0)),
            ["DV005"] = Steps(
                ("Cấy trụ Implant, khâu đóng vết mổ (đặt cọc)", 10000000),
                ("Cắt chỉ, kiểm tra lành thương", 0),
                ("Gắn trụ abutment, lấy dấu làm răng sứ", 3000000),
                ("Thử và gắn mão sứ trên Implant", 5000000)),

            // Niềng răng thẩm mỹ
            ["DV006-01"] = Steps(
                ("Lấy dấu, chụp phim, lập kế hoạch chỉnh nha (đặt cọc)", 3000000),
                ("Gắn mắc cài, lắp dây cung", 7000000),
                ("Tái khám định kỳ, thay dây cung", 4000000),
                ("Tháo mắc cài, đánh bóng, gắn hàm duy trì", 4000000)),
            ["DV006-02"] = Steps(
                ("Lấy dấu, chụp phim, lập kế hoạch chỉnh nha (đặt cọc)", 5000000),
                ("Gắn mắc cài sứ, lắp dây cung", 12000000),
                ("Tái khám định kỳ, thay dây cung", 7000000),
                ("Tháo mắc cài, đánh bóng, gắn hàm duy trì", 6000000)),
            ["DV006-03"] = Steps(
                ("Quét dấu 3D, lập kế hoạch dịch chuyển răng (đặt cọc)", 10000000),
                ("Gắn attachment, giao bộ khay đầu", 20000000),
                ("Tái khám, nhận bộ khay tiếp theo", 10000000),
                ("Kết thúc điều trị, giao khay duy trì", 5000000)),
            ["DV006-06"] = Steps(
                ("Lấy dấu, chụp phim, lập kế hoạch chỉnh nha (đặt cọc)", 2000000),
                ("Gắn khí cụ hoặc mắc cài", 5000000),
                ("Tái khám định kỳ, điều chỉnh khí cụ", 3000000),
                ("Tháo khí cụ, gắn hàm duy trì", 2000000)),

            // Bọc răng sứ (price of one tooth)
            ["DV012-01"] = Crown(2500000),
            ["DV012-02"] = Crown(4000000),
            ["DV012-03"] = Crown(5500000),
            ["DV012-04"] = Crown(4500000),
            ["DV012-05"] = Crown(6500000),
            ["DV012-06"] = Crown(8000000),
            ["DV012-07"] = Crown(5500000, "Khám, mài mặt ngoài răng, lấy dấu (đặt cọc)", "Thử mặt dán sứ", "Dán sứ Veneer, chỉnh khớp cắn"),

            // Nha khoa tổng quát
            ["DV024-01"] = Steps(("Gây tê, nhổ răng", 500000)),
            ["DV024-02"] = Steps(("Làm sạch lỗ sâu, trám composite", 400000)),
            ["DV024-03"] = Steps(("Làm sạch lỗ sâu, hàn GIC", 300000)),
            ["DV024-04"] = Steps(("Lấy cao răng, đánh bóng hai hàm", 300000)),
            ["DV024-05"] = Steps(("Mở tủy, lấy tủy, đặt thuốc", 750000), ("Làm sạch, trám bít ống tủy", 750000)),
            ["DV024-06"] = Steps(("Lấy cao răng, tẩy trắng tại ghế", 2000000), ("Kiểm tra màu, giao máng tẩy trắng tại nhà", 500000)),
            ["DV024-07"] = Steps(("Đính đá lên răng", 350000)),
            ["DV024-08"] = Crown(7500000, "Mài cùi răng trụ, lấy dấu, gắn cầu tạm (đặt cọc)", "Thử sườn cầu răng sứ", "Gắn cầu răng sứ, chỉnh khớp cắn"),
            ["DV024-09"] = Steps(("Lấy dấu hai hàm (đặt cọc)", 1000000), ("Ghi khớp cắn, thử răng", 0), ("Giao hàm, chỉnh sửa điểm cộm", 2000000)),
            ["DV024-10"] = Steps(("Gây tê, cắt lợi", 1800000), ("Cắt chỉ, kiểm tra lành thương", 0)),
            ["DV024-11"] = Steps(("Lấy cao răng, làm sạch túi lợi, hướng dẫn vệ sinh", 500000), ("Tái khám, đánh giá lợi", 0)),
            ["DV024-12"] = Steps(
                ("Cạo vôi, làm nhẵn mặt chân răng hàm trên", 750000),
                ("Cạo vôi, làm nhẵn mặt chân răng hàm dưới", 750000),
                ("Tái đánh giá mô nha chu", 0)),
        };

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        // The template as stored (JSON list of { content, amount }), or null when the code has none
        public static string? For(string code) =>
            Templates.TryGetValue(code, out var steps)
                ? JsonSerializer.Serialize(steps.Select(s => new { content = s.Content, amount = s.Amount }), Json)
                : null;

        public static IEnumerable<string> Codes => Templates.Keys;
    }
}
