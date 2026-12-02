using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Vendors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Vendors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Issue1099 = table.Column<bool>(type: "boolean", nullable: false),
                    TaxIdKind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    TaxIdLastFour = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    TaxIdFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EncryptedTaxId = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vendors", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vendors_TaxIdFingerprint",
                table: "Vendors",
                column: "TaxIdFingerprint");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Vendors");
        }
    }
}
