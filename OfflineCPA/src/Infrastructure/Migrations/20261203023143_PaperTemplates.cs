using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaperTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PaperRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Format = table.Column<int>(type: "integer", nullable: false),
                    ReadStage = table.Column<int>(type: "integer", nullable: false),
                    MaskStage = table.Column<int>(type: "integer", nullable: false),
                    IdentifyStage = table.Column<int>(type: "integer", nullable: false),
                    LayoutStage = table.Column<int>(type: "integer", nullable: false),
                    ReadyStage = table.Column<int>(type: "integer", nullable: false),
                    SuggestedKindId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    SuggestedScore = table.Column<int>(type: "integer", nullable: false),
                    SuggestedEvidenceJson = table.Column<string>(type: "text", nullable: false),
                    KindId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ErrorMessage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    MaskedModelJson = table.Column<string>(type: "text", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaperRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PaperTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    KindId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Format = table.Column<int>(type: "integer", nullable: false),
                    LayoutFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FieldMapJson = table.Column<string>(type: "text", nullable: false),
                    OptionsJson = table.Column<string>(type: "text", nullable: false),
                    TimesUsed = table.Column<int>(type: "integer", nullable: false),
                    LastUsedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LayoutConfirmed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaperTemplates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaperRecords_KindId",
                table: "PaperRecords",
                column: "KindId");

            migrationBuilder.CreateIndex(
                name: "IX_PaperRecords_TemplateId",
                table: "PaperRecords",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_PaperTemplates_KindId_Format_LayoutFingerprint",
                table: "PaperTemplates",
                columns: new[] { "KindId", "Format", "LayoutFingerprint" });

            // Every existing CSV profile becomes a statement template: its BankName
            // is the template name, each statement field maps to its header name, and
            // the options carry the rest. PaperFormat.Csv is 4. LayoutFingerprint is
            // null because a profile has no headers.
            migrationBuilder.Sql("""
                INSERT INTO "PaperTemplates" ("Id", "Name", "KindId", "Format", "LayoutFingerprint", "FieldMapJson", "OptionsJson", "TimesUsed", "LastUsedUtc", "LayoutConfirmed")
                SELECT "Id",
                       "BankName",
                       'statement',
                       4,
                       NULL,
                       jsonb_build_object(
                           'date', jsonb_build_object('header', "DateColumn"),
                           'description', jsonb_build_object('header', "DescriptionColumn"),
                           'amount', CASE WHEN "AmountColumn" IS NULL THEN NULL ELSE jsonb_build_object('header', "AmountColumn") END,
                           'debit', CASE WHEN "DebitColumn" IS NULL THEN NULL ELSE jsonb_build_object('header', "DebitColumn") END,
                           'credit', CASE WHEN "CreditColumn" IS NULL THEN NULL ELSE jsonb_build_object('header', "CreditColumn") END,
                           'balance', CASE WHEN "BalanceColumn" IS NULL THEN NULL ELSE jsonb_build_object('header', "BalanceColumn") END
                       )::text,
                       jsonb_build_object(
                           'dateStyle', "DateFormat",
                           'amountLayout', CASE "AmountLayout" WHEN 0 THEN 'Signed' WHEN 1 THEN 'SignedReversed' WHEN 2 THEN 'DebitCredit' WHEN 3 THEN 'Indicator' END,
                           'debitsCarryMinus', "DebitsCarryMinus",
                           'indicatorColumn', "IndicatorColumn",
                           'moneyInMarker', "MoneyInMarker",
                           'moneyOutMarker', "MoneyOutMarker",
                           'balanceMeaning', CASE "BalanceMeaning" WHEN 0 THEN 'FromAccountType' WHEN 1 THEN 'Available' WHEN 2 THEN 'Owed' END
                       )::text,
                       0,
                       NULL,
                       "LayoutConfirmed"
                FROM "CsvMappingProfiles";
                """);

            migrationBuilder.DropTable(
                name: "CsvMappingProfiles");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaperRecords");

            migrationBuilder.DropTable(
                name: "PaperTemplates");

            migrationBuilder.CreateTable(
                name: "CsvMappingProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AmountLayout = table.Column<int>(type: "integer", nullable: false),
                    BalanceColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    BalanceMeaning = table.Column<int>(type: "integer", nullable: false),
                    BankName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreditColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DateColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DateFormat = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DebitColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DebitsCarryMinus = table.Column<bool>(type: "boolean", nullable: false),
                    DescriptionColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IndicatorColumn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LayoutConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    MoneyInMarker = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    MoneyOutMarker = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CsvMappingProfiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CsvMappingProfiles_BankName",
                table: "CsvMappingProfiles",
                column: "BankName",
                unique: true);
        }
    }
}
