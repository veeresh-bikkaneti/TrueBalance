using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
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
                    TaxYear = table.Column<int>(type: "integer", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: true),
                    MethodChanged = table.Column<bool>(type: "boolean", nullable: true),
                    OpeningInventory = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Labor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Materials = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    OtherCosts = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ClosingInventory = table.Column<decimal>(type: "numeric(18,2)", nullable: false)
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
