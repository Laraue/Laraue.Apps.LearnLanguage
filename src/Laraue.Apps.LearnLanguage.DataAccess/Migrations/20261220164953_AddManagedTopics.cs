using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261220164953_AddManagedTopics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The topics were 2533 labels written for the words, the new ones are the situations of topics.json (LAN-62).
        // The old rows are removed here with the word links and the users' selections (the foreign keys cascade);
        // DictionarySync adds the new ones at startup. EF would generate 2533 DeleteData calls for the old HasData.
        migrationBuilder.Sql("DELETE FROM topics");

        migrationBuilder.AddColumn<bool>(
            name: "is_enabled",
            table: "topics",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<int>(
            name: "order",
            table: "topics",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "topic_names",
            columns: table => new
            {
                topic_id = table.Column<long>(type: "bigint", nullable: false),
                language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                text = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_topic_names", x => new { x.topic_id, x.language });
                table.ForeignKey(
                    name: "fk_topic_names_topics_topic_id",
                    column: x => x.topic_id,
                    principalTable: "topics",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_topics_name",
            table: "topics",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The old topics are not restored: they were a seed of the previous model.
        migrationBuilder.DropTable(
            name: "topic_names");

        migrationBuilder.DropIndex(
            name: "ix_topics_name",
            table: "topics");

        migrationBuilder.DropColumn(
            name: "is_enabled",
            table: "topics");

        migrationBuilder.DropColumn(
            name: "order",
            table: "topics");
    }
}
