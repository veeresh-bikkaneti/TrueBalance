using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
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
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxIdFingerprint",
                table: "Vendors",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendors_TaxIdFingerprint",
                table: "Vendors",
                column: "TaxIdFingerprint");
        }
    }
}
