using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class DropStoredTaxIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vendors_TaxIdFingerprint",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "EncryptedTaxId",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "TaxIdFingerprint",
                table: "Vendors");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "EncryptedTaxId",
                table: "Vendors",
                type: "BLOB",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxIdFingerprint",
                table: "Vendors",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendors_TaxIdFingerprint",
                table: "Vendors",
                column: "TaxIdFingerprint");
        }
    }
}
