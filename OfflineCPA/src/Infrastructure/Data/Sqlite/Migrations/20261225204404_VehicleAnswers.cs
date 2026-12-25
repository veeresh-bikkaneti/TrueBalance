using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class VehicleAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VehicleAnswers",
                columns: table => new
                {
                    TaxYear = table.Column<int>(type: "INTEGER", nullable: false),
                    PlacedInService = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    PersonalUse = table.Column<bool>(type: "INTEGER", nullable: true),
                    OtherVehicle = table.Column<bool>(type: "INTEGER", nullable: true),
                    Evidence = table.Column<bool>(type: "INTEGER", nullable: true),
                    WrittenEvidence = table.Column<bool>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleAnswers", x => x.TaxYear);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VehicleAnswers");
        }
    }
}
