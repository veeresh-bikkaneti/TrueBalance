using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class TaxPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Shareholders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shareholders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TaxPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TaxYear = table.Column<int>(type: "INTEGER", nullable: false),
                    Who = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    ShareholderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Federal = table.Column<bool>(type: "INTEGER", nullable: false),
                    StateName = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    Type = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    Quarter = table.Column<int>(type: "INTEGER", nullable: true),
                    DatePaid = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    Confirmation = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PaidFromAccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CompanyAccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PaperId = table.Column<Guid>(type: "TEXT", nullable: true),
                    DifferentFromLineIds = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaxPayments_Shareholders_ShareholderId",
                        column: x => x.ShareholderId,
                        principalTable: "Shareholders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxPayments_ShareholderId",
                table: "TaxPayments",
                column: "ShareholderId");

            migrationBuilder.CreateIndex(
                name: "IX_TaxPayments_TaxYear",
                table: "TaxPayments",
                column: "TaxYear");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaxPayments");

            migrationBuilder.DropTable(
                name: "Shareholders");
        }
    }
}
