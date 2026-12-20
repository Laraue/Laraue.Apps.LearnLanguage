using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261220180949_BackfillMainLanguage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Users who already took a quiz but have no main language get the language of their latest quiz, so the
        // language picker is not shown to them again (LAN-64). Users without a quiz stay as they are.
        migrationBuilder.Sql(
            """
            UPDATE users u
            SET language_to_learn_id = q.language_id
            FROM (
                SELECT DISTINCT ON (user_id) user_id, language_id
                FROM user_quizzes
                ORDER BY user_id, id DESC
            ) q
            WHERE q.user_id = u.id AND u.language_to_learn_id IS NULL
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The filled languages are not cleared: they can't be told from the ones the users chose.
    }
}
