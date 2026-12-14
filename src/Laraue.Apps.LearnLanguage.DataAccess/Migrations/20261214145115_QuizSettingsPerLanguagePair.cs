using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class QuizSettingsPerLanguagePair : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_user_quiz_topics",
                table: "user_quiz_topics");

            migrationBuilder.DropPrimaryKey(
                name: "pk_user_quiz_cefr_levels",
                table: "user_quiz_cefr_levels");

            migrationBuilder.DropPrimaryKey(
                name: "pk_text_drafts",
                table: "text_drafts");

            migrationBuilder.AddColumn<long>(
                name: "language_id",
                table: "user_quiz_topics",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "language_id",
                table: "user_quiz_cefr_levels",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "language_id",
                table: "text_drafts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Until now the settings were shared by all pairs: they go to the pair the user has now (the saved one,
            // or the pair of the latest quiz). A selection of a user without any pair can't be placed and is dropped,
            // and so are the ticked words of texts, which are only a draft.
            foreach (var table in new[] { "user_quiz_topics", "user_quiz_cefr_levels" })
            {
                migrationBuilder.Sql($@"
                    UPDATE {table} AS t SET language_id = COALESCE(
                        (SELECT u.language_to_learn_id FROM users AS u WHERE u.id = t.user_id),
                        (SELECT q.language_id FROM user_quizzes AS q WHERE q.user_id = t.user_id ORDER BY q.id DESC LIMIT 1),
                        0);
                    DELETE FROM {table} WHERE language_id = 0;");
            }

            migrationBuilder.Sql("DELETE FROM text_drafts;");

            migrationBuilder.AddPrimaryKey(
                name: "pk_user_quiz_topics",
                table: "user_quiz_topics",
                columns: new[] { "user_id", "language_id", "topic_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_user_quiz_cefr_levels",
                table: "user_quiz_cefr_levels",
                columns: new[] { "user_id", "language_id", "cefr_level_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_text_drafts",
                table: "text_drafts",
                columns: new[] { "user_id", "language_id" });

            migrationBuilder.CreateIndex(
                name: "ix_user_quiz_topics_language_id",
                table: "user_quiz_topics",
                column: "language_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_quiz_cefr_levels_language_id",
                table: "user_quiz_cefr_levels",
                column: "language_id");

            migrationBuilder.AddForeignKey(
                name: "fk_user_quiz_cefr_levels_languages_language_id",
                table: "user_quiz_cefr_levels",
                column: "language_id",
                principalTable: "languages",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_user_quiz_topics_languages_language_id",
                table: "user_quiz_topics",
                column: "language_id",
                principalTable: "languages",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_user_quiz_cefr_levels_languages_language_id",
                table: "user_quiz_cefr_levels");

            migrationBuilder.DropForeignKey(
                name: "fk_user_quiz_topics_languages_language_id",
                table: "user_quiz_topics");

            migrationBuilder.DropPrimaryKey(
                name: "pk_user_quiz_topics",
                table: "user_quiz_topics");

            migrationBuilder.DropIndex(
                name: "ix_user_quiz_topics_language_id",
                table: "user_quiz_topics");

            migrationBuilder.DropPrimaryKey(
                name: "pk_user_quiz_cefr_levels",
                table: "user_quiz_cefr_levels");

            migrationBuilder.DropIndex(
                name: "ix_user_quiz_cefr_levels_language_id",
                table: "user_quiz_cefr_levels");

            migrationBuilder.DropPrimaryKey(
                name: "pk_text_drafts",
                table: "text_drafts");

            migrationBuilder.DropColumn(
                name: "language_id",
                table: "user_quiz_topics");

            migrationBuilder.DropColumn(
                name: "language_id",
                table: "user_quiz_cefr_levels");

            migrationBuilder.DropColumn(
                name: "language_id",
                table: "text_drafts");

            migrationBuilder.AddPrimaryKey(
                name: "pk_user_quiz_topics",
                table: "user_quiz_topics",
                columns: new[] { "user_id", "topic_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_user_quiz_cefr_levels",
                table: "user_quiz_cefr_levels",
                columns: new[] { "user_id", "cefr_level_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_text_drafts",
                table: "text_drafts",
                column: "user_id");
        }
    }
}
