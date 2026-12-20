using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PaperLeftOut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LeftOutOnPurpose",
                table: "PaperRecords",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // TD-087: existing books already have account 3000 without a kind, and the seeder never
            // rewrites a stored row, so the kind is backfilled here. 12 is AccountKind.StartingBalances,
            // which is appended last on purpose: the kind is stored as its ordinal.
            migrationBuilder.Sql(
                "UPDATE \"Accounts\" SET \"Kind\" = 12 WHERE \"Code\" = '3000' AND \"Kind\" IS NULL;");
        }

        /// <inheritdoc />
        // The TD-087 backfill is not reversed: the enum member stays, so an existing kind value is
        // still readable and only the new column is dropped.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LeftOutOnPurpose",
                table: "PaperRecords");
        }
    }
}
