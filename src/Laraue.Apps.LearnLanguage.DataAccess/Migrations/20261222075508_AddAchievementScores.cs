using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261222075508_AddAchievementScores : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "user_achievement_scores",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                points = table.Column<int>(type: "integer", nullable: false),
                reached_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_achievement_scores", x => x.user_id);
                table.ForeignKey(
                    name: "fk_user_achievement_scores_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_user_achievement_scores_points_reached_at_user_id",
            table: "user_achievement_scores",
            columns: new[] { "points", "reached_at", "user_id" },
            descending: new[] { true, false, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "user_achievement_scores");
    }
}
