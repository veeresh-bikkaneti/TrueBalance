using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PayrollTaxPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PayrollTaxPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Form = table.Column<string>(type: "TEXT", nullable: false),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    Quarter = table.Column<int>(type: "INTEGER", nullable: true),
                    PaidFromAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PostedEntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollTaxPayments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayrollTaxPaymentLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    PayrollTaxPaymentId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollTaxPaymentLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayrollTaxPaymentLines_PayrollTaxPayments_PayrollTaxPaymentId",
                        column: x => x.PayrollTaxPaymentId,
                        principalTable: "PayrollTaxPayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollTaxPaymentLines_PayrollTaxPaymentId",
                table: "PayrollTaxPaymentLines",
                column: "PayrollTaxPaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollTaxPayments_PostedEntryId",
                table: "PayrollTaxPayments",
                column: "PostedEntryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PayrollTaxPaymentLines");

            migrationBuilder.DropTable(
                name: "PayrollTaxPayments");
        }
    }
}
