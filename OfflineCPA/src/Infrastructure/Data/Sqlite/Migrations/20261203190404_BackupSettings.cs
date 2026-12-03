using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Data.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class BackupSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BackupFolder",
                table: "BookSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "BackupRemindAfterUtc",
                table: "BookSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BackupReminderDays",
                table: "BookSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BackupTipDismissedForFolder",
                table: "BookSettings",
                type: "TEXT",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastBackupAtUtc",
                table: "BookSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastPassphraseChangeAtUtc",
                table: "BookSettings",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BackupFolder",
                table: "BookSettings");

            migrationBuilder.DropColumn(
                name: "BackupRemindAfterUtc",
                table: "BookSettings");

            migrationBuilder.DropColumn(
                name: "BackupReminderDays",
                table: "BookSettings");

            migrationBuilder.DropColumn(
                name: "BackupTipDismissedForFolder",
                table: "BookSettings");

            migrationBuilder.DropColumn(
                name: "LastBackupAtUtc",
                table: "BookSettings");

            migrationBuilder.DropColumn(
                name: "LastPassphraseChangeAtUtc",
                table: "BookSettings");
        }
    }
}
