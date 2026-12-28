using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <summary>TD-045: a dropped column can linger in freed pages, so the store is rewritten. On its own so it can run again.</summary>
    public partial class PurgeStoredTaxIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EF keeps SQLite in write-ahead mode, so the log is emptied into the rewritten file too.
            migrationBuilder.Sql("VACUUM;", suppressTransaction: true);
            migrationBuilder.Sql("PRAGMA wal_checkpoint(TRUNCATE);", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: deleted values are gone.
        }
    }
}
