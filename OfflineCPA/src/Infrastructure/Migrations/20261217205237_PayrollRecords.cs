using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayrollRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PayrollRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Gross = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Net = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    WageAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    NetAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostedEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayrollWithholdingLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PayrollRecordId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollWithholdingLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayrollWithholdingLines_PayrollRecords_PayrollRecordId",
                        column: x => x.PayrollRecordId,
                        principalTable: "PayrollRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRecords_PeriodEnd",
                table: "PayrollRecords",
                column: "PeriodEnd");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRecords_PeriodStart",
                table: "PayrollRecords",
                column: "PeriodStart");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRecords_PostedEntryId",
                table: "PayrollRecords",
                column: "PostedEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollWithholdingLines_PayrollRecordId",
                table: "PayrollWithholdingLines",
                column: "PayrollRecordId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PayrollWithholdingLines");

            migrationBuilder.DropTable(
                name: "PayrollRecords");
        }
    }
}
