using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayrollRunDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExpenseAccountId",
                table: "PayrollWithholdingLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Side",
                table: "PayrollWithholdingLines",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxType",
                table: "PayrollWithholdingLines",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Box1Wages",
                table: "PayrollRecords",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Box3Wages",
                table: "PayrollRecords",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Box5Wages",
                table: "PayrollRecords",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayDate",
                table: "PayrollRecords",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PersonLabel",
                table: "PayrollRecords",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRecords_PayDate",
                table: "PayrollRecords",
                column: "PayDate");
            migrationBuilder.Sql("UPDATE \"PayrollRecords\" SET \"PayDate\" = \"PeriodEnd\" WHERE \"PayDate\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PayrollRecords_PayDate",
                table: "PayrollRecords");

            migrationBuilder.DropColumn(
                name: "ExpenseAccountId",
                table: "PayrollWithholdingLines");

            migrationBuilder.DropColumn(
                name: "Side",
                table: "PayrollWithholdingLines");

            migrationBuilder.DropColumn(
                name: "TaxType",
                table: "PayrollWithholdingLines");

            migrationBuilder.DropColumn(
                name: "Box1Wages",
                table: "PayrollRecords");

            migrationBuilder.DropColumn(
                name: "Box3Wages",
                table: "PayrollRecords");

            migrationBuilder.DropColumn(
                name: "Box5Wages",
                table: "PayrollRecords");

            migrationBuilder.DropColumn(
                name: "PayDate",
                table: "PayrollRecords");

            migrationBuilder.DropColumn(
                name: "PersonLabel",
                table: "PayrollRecords");
        }
    }
}
