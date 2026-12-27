using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class CostOfGoodsAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CostOfGoodsAnswers",
                columns: table => new
                {
                    TaxYear = table.Column<int>(type: "INTEGER", nullable: false),
                    Method = table.Column<int>(type: "INTEGER", nullable: true),
                    MethodChanged = table.Column<bool>(type: "INTEGER", nullable: true),
                    OpeningInventory = table.Column<decimal>(type: "TEXT", nullable: false),
                    Labor = table.Column<decimal>(type: "TEXT", nullable: false),
                    Materials = table.Column<decimal>(type: "TEXT", nullable: false),
                    OtherCosts = table.Column<decimal>(type: "TEXT", nullable: false),
                    ClosingInventory = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CostOfGoodsAnswers", x => x.TaxYear);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CostOfGoodsAnswers");
        }
    }
}
