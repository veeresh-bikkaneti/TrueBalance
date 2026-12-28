using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HouseholdBooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "InsuranceAnswer",
                table: "Expenses",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "PurposeRequired",
                table: "Expenses",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "BookLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReclassEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Role = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    PostedHere = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookLinks_JournalEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "JournalEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookLinks_EntryId_Role",
                table: "BookLinks",
                columns: new[] { "EntryId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookLinks_Source_SourceId",
                table: "BookLinks",
                columns: new[] { "Source", "SourceId" },
                unique: true);

            // Household books have no business purpose: open rows with a known "paid with" become ready.
            // NeedsDetails = 0, ReadyToPost = 3, NotKnown = 3.
            migrationBuilder.Sql(
                "UPDATE \"Expenses\" SET \"PurposeRequired\" = FALSE WHERE EXISTS (SELECT 1 FROM \"BookSettings\" WHERE \"Chart\" = 'household');");
            migrationBuilder.Sql(
                "UPDATE \"Expenses\" SET \"Status\" = 3 WHERE \"PurposeRequired\" = FALSE AND \"Status\" = 0 AND \"PaidWith\" <> 3;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookLinks");

            migrationBuilder.DropColumn(
                name: "InsuranceAnswer",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "PurposeRequired",
                table: "Expenses");
        }
    }
}
