using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PayDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Form = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Quarter = table.Column<int>(type: "integer", nullable: true),
                    PaidFromAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostedEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollTaxPayments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayrollTaxPaymentLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PayrollTaxPaymentId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollTaxPaymentLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayrollTaxPaymentLines_PayrollTaxPayments_PayrollTaxPayment~",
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
