using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class TripsAndExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Destination",
                table: "MileageLog",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsPersonal",
                table: "MileageLog",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "SourcePaperId",
                table: "MileageLog",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StartingPoint",
                table: "MileageLog",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Vehicle",
                table: "MileageLog",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    PaidTo = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    Purpose = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    PaidWith = table.Column<int>(type: "INTEGER", nullable: false),
                    ReceiptKept = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReceiptPaperId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CategoryAccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreditAccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MatchedStagedRowId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MatchedEntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PersonalCardChoice = table.Column<int>(type: "INTEGER", nullable: true),
                    SourcePaperId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    PostedEntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MileageLog_Date",
                table: "MileageLog",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_MileageLog_SourcePaperId",
                table: "MileageLog",
                column: "SourcePaperId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CreditAccountId",
                table: "Expenses",
                column: "CreditAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_Date",
                table: "Expenses",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_MatchedEntryId",
                table: "Expenses",
                column: "MatchedEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_MatchedStagedRowId",
                table: "Expenses",
                column: "MatchedStagedRowId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_SourcePaperId",
                table: "Expenses",
                column: "SourcePaperId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_Status",
                table: "Expenses",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Expenses");

            migrationBuilder.DropIndex(
                name: "IX_MileageLog_Date",
                table: "MileageLog");

            migrationBuilder.DropIndex(
                name: "IX_MileageLog_SourcePaperId",
                table: "MileageLog");

            migrationBuilder.DropColumn(
                name: "Destination",
                table: "MileageLog");

            migrationBuilder.DropColumn(
                name: "IsPersonal",
                table: "MileageLog");

            migrationBuilder.DropColumn(
                name: "SourcePaperId",
                table: "MileageLog");

            migrationBuilder.DropColumn(
                name: "StartingPoint",
                table: "MileageLog");

            migrationBuilder.DropColumn(
                name: "Vehicle",
                table: "MileageLog");
        }
    }
}
