using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQueueExamClock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ElapsedSeconds",
                table: "QueueEntries",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RunningSince",
                table: "QueueEntries",
                type: "datetimeoffset",
                nullable: true);

            // Finished turns: the time counted is start to finish (the time at imaging was not tracked before)
            migrationBuilder.Sql(@"UPDATE QueueEntries SET ElapsedSeconds = DATEDIFF(second, StartedAt, CompletedAt)
WHERE StartedAt IS NOT NULL AND CompletedAt IS NOT NULL AND CompletedAt > StartedAt");
            // Examinations going on now keep counting from their start
            migrationBuilder.Sql(@"UPDATE QueueEntries SET RunningSince = StartedAt
WHERE QueueType = 'Examination' AND Status = 'IN_PROGRESS' AND StartedAt IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ElapsedSeconds",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "RunningSince",
                table: "QueueEntries");
        }
    }
}
