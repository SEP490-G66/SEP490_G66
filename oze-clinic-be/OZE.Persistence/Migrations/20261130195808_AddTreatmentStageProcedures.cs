using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTreatmentStageProcedures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Result",
                table: "TreatmentPlanStages",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TreatmentStageProcedures",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TreatmentPlanStageId = table.Column<long>(type: "bigint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TreatmentStageProcedures", x => x.Id);
                    table.CheckConstraint("CK_TreatmentStageProcedures_Quantity", "[Quantity] >= 1");
                    table.CheckConstraint("CK_TreatmentStageProcedures_UnitPrice", "[UnitPrice] >= 0");
                    table.ForeignKey(
                        name: "FK_TreatmentStageProcedures_Stages",
                        column: x => x.TreatmentPlanStageId,
                        principalTable: "TreatmentPlanStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TreatmentStageProcedures_StageId",
                table: "TreatmentStageProcedures",
                columns: new[] { "TreatmentPlanStageId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "Result",
                table: "TreatmentPlanStages");
        }
    }
}
