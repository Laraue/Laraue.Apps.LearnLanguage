using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261216124048_AddQueuedUpdateChatId : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "chat_id",
            table: "updates",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.CreateIndex(
            name: "ix_updates_chat_id_id",
            table: "updates",
            columns: new[] { "chat_id", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_updates_chat_id_id",
            table: "updates");

        migrationBuilder.DropColumn(
            name: "chat_id",
            table: "updates");
    }
}
