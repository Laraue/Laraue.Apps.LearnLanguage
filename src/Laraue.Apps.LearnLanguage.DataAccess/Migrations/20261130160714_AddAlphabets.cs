using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Laraue.Apps.LearnLanguage.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddAlphabets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "scripts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    language_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scripts", x => x.id);
                    table.ForeignKey(
                        name: "fk_scripts_languages_language_id",
                        column: x => x.language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "letter_quizzes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    script_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_letter_quizzes", x => x.id);
                    table.ForeignKey(
                        name: "fk_letter_quizzes_scripts_script_id",
                        column: x => x.script_id,
                        principalTable: "scripts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_letter_quizzes_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "letters",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    script_id = table.Column<long>(type: "bigint", nullable: false),
                    text = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_letters", x => x.id);
                    table.ForeignKey(
                        name: "fk_letters_scripts_script_id",
                        column: x => x.script_id,
                        principalTable: "scripts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "learned_letters",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    letter_id = table.Column<long>(type: "bigint", nullable: false),
                    win_streak_count = table.Column<int>(type: "integer", nullable: false),
                    learned_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_learned_letters", x => new { x.user_id, x.letter_id });
                    table.ForeignKey(
                        name: "fk_learned_letters_letters_letter_id",
                        column: x => x.letter_id,
                        principalTable: "letters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_learned_letters_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "letter_quiz_questions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    quiz_id = table.Column<long>(type: "bigint", nullable: false),
                    letter_id = table.Column<long>(type: "bigint", nullable: false),
                    answered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    option_ids = table.Column<long[]>(type: "bigint[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_letter_quiz_questions", x => x.id);
                    table.ForeignKey(
                        name: "fk_letter_quiz_questions_letter_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "letter_quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_letter_quiz_questions_letters_letter_id",
                        column: x => x.letter_id,
                        principalTable: "letters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "scripts",
                columns: new[] { "id", "language_id", "name" },
                values: new object[,]
                {
                    { 1L, 2L, "cyrillic" },
                    { 2L, 4L, "hiragana" },
                    { 3L, 4L, "katakana" },
                    { 4L, 8L, "devanagari" },
                    { 5L, 10L, "arabic" },
                    { 6L, 11L, "persian" }
                });

            migrationBuilder.InsertData(
                table: "letters",
                columns: new[] { "id", "name", "order", "script_id", "text" },
                values: new object[,]
                {
                    { 101L, "a", 1, 1L, "А а" },
                    { 102L, "b", 2, 1L, "Б б" },
                    { 103L, "v", 3, 1L, "В в" },
                    { 104L, "g", 4, 1L, "Г г" },
                    { 105L, "d", 5, 1L, "Д д" },
                    { 106L, "ye", 6, 1L, "Е е" },
                    { 107L, "yo", 7, 1L, "Ё ё" },
                    { 108L, "zh", 8, 1L, "Ж ж" },
                    { 109L, "z", 9, 1L, "З з" },
                    { 110L, "i", 10, 1L, "И и" },
                    { 111L, "j", 11, 1L, "Й й" },
                    { 112L, "k", 12, 1L, "К к" },
                    { 113L, "l", 13, 1L, "Л л" },
                    { 114L, "m", 14, 1L, "М м" },
                    { 115L, "n", 15, 1L, "Н н" },
                    { 116L, "o", 16, 1L, "О о" },
                    { 117L, "p", 17, 1L, "П п" },
                    { 118L, "r", 18, 1L, "Р р" },
                    { 119L, "s", 19, 1L, "С с" },
                    { 120L, "t", 20, 1L, "Т т" },
                    { 121L, "u", 21, 1L, "У у" },
                    { 122L, "f", 22, 1L, "Ф ф" },
                    { 123L, "kh", 23, 1L, "Х х" },
                    { 124L, "ts", 24, 1L, "Ц ц" },
                    { 125L, "ch", 25, 1L, "Ч ч" },
                    { 126L, "sh", 26, 1L, "Ш ш" },
                    { 127L, "shch", 27, 1L, "Щ щ" },
                    { 128L, "hard sign", 28, 1L, "Ъ ъ" },
                    { 129L, "y", 29, 1L, "Ы ы" },
                    { 130L, "soft sign", 30, 1L, "Ь ь" },
                    { 131L, "e", 31, 1L, "Э э" },
                    { 132L, "yu", 32, 1L, "Ю ю" },
                    { 133L, "ya", 33, 1L, "Я я" },
                    { 201L, "a", 1, 2L, "あ" },
                    { 202L, "i", 2, 2L, "い" },
                    { 203L, "u", 3, 2L, "う" },
                    { 204L, "e", 4, 2L, "え" },
                    { 205L, "o", 5, 2L, "お" },
                    { 206L, "ka", 6, 2L, "か" },
                    { 207L, "ki", 7, 2L, "き" },
                    { 208L, "ku", 8, 2L, "く" },
                    { 209L, "ke", 9, 2L, "け" },
                    { 210L, "ko", 10, 2L, "こ" },
                    { 211L, "sa", 11, 2L, "さ" },
                    { 212L, "shi", 12, 2L, "し" },
                    { 213L, "su", 13, 2L, "す" },
                    { 214L, "se", 14, 2L, "せ" },
                    { 215L, "so", 15, 2L, "そ" },
                    { 216L, "ta", 16, 2L, "た" },
                    { 217L, "chi", 17, 2L, "ち" },
                    { 218L, "tsu", 18, 2L, "つ" },
                    { 219L, "te", 19, 2L, "て" },
                    { 220L, "to", 20, 2L, "と" },
                    { 221L, "na", 21, 2L, "な" },
                    { 222L, "ni", 22, 2L, "に" },
                    { 223L, "nu", 23, 2L, "ぬ" },
                    { 224L, "ne", 24, 2L, "ね" },
                    { 225L, "no", 25, 2L, "の" },
                    { 226L, "ha", 26, 2L, "は" },
                    { 227L, "hi", 27, 2L, "ひ" },
                    { 228L, "fu", 28, 2L, "ふ" },
                    { 229L, "he", 29, 2L, "へ" },
                    { 230L, "ho", 30, 2L, "ほ" },
                    { 231L, "ma", 31, 2L, "ま" },
                    { 232L, "mi", 32, 2L, "み" },
                    { 233L, "mu", 33, 2L, "む" },
                    { 234L, "me", 34, 2L, "め" },
                    { 235L, "mo", 35, 2L, "も" },
                    { 236L, "ya", 36, 2L, "や" },
                    { 237L, "yu", 37, 2L, "ゆ" },
                    { 238L, "yo", 38, 2L, "よ" },
                    { 239L, "ra", 39, 2L, "ら" },
                    { 240L, "ri", 40, 2L, "り" },
                    { 241L, "ru", 41, 2L, "る" },
                    { 242L, "re", 42, 2L, "れ" },
                    { 243L, "ro", 43, 2L, "ろ" },
                    { 244L, "wa", 44, 2L, "わ" },
                    { 245L, "wo", 45, 2L, "を" },
                    { 246L, "n", 46, 2L, "ん" },
                    { 301L, "a", 1, 3L, "ア" },
                    { 302L, "i", 2, 3L, "イ" },
                    { 303L, "u", 3, 3L, "ウ" },
                    { 304L, "e", 4, 3L, "エ" },
                    { 305L, "o", 5, 3L, "オ" },
                    { 306L, "ka", 6, 3L, "カ" },
                    { 307L, "ki", 7, 3L, "キ" },
                    { 308L, "ku", 8, 3L, "ク" },
                    { 309L, "ke", 9, 3L, "ケ" },
                    { 310L, "ko", 10, 3L, "コ" },
                    { 311L, "sa", 11, 3L, "サ" },
                    { 312L, "shi", 12, 3L, "シ" },
                    { 313L, "su", 13, 3L, "ス" },
                    { 314L, "se", 14, 3L, "セ" },
                    { 315L, "so", 15, 3L, "ソ" },
                    { 316L, "ta", 16, 3L, "タ" },
                    { 317L, "chi", 17, 3L, "チ" },
                    { 318L, "tsu", 18, 3L, "ツ" },
                    { 319L, "te", 19, 3L, "テ" },
                    { 320L, "to", 20, 3L, "ト" },
                    { 321L, "na", 21, 3L, "ナ" },
                    { 322L, "ni", 22, 3L, "ニ" },
                    { 323L, "nu", 23, 3L, "ヌ" },
                    { 324L, "ne", 24, 3L, "ネ" },
                    { 325L, "no", 25, 3L, "ノ" },
                    { 326L, "ha", 26, 3L, "ハ" },
                    { 327L, "hi", 27, 3L, "ヒ" },
                    { 328L, "fu", 28, 3L, "フ" },
                    { 329L, "he", 29, 3L, "ヘ" },
                    { 330L, "ho", 30, 3L, "ホ" },
                    { 331L, "ma", 31, 3L, "マ" },
                    { 332L, "mi", 32, 3L, "ミ" },
                    { 333L, "mu", 33, 3L, "ム" },
                    { 334L, "me", 34, 3L, "メ" },
                    { 335L, "mo", 35, 3L, "モ" },
                    { 336L, "ya", 36, 3L, "ヤ" },
                    { 337L, "yu", 37, 3L, "ユ" },
                    { 338L, "yo", 38, 3L, "ヨ" },
                    { 339L, "ra", 39, 3L, "ラ" },
                    { 340L, "ri", 40, 3L, "リ" },
                    { 341L, "ru", 41, 3L, "ル" },
                    { 342L, "re", 42, 3L, "レ" },
                    { 343L, "ro", 43, 3L, "ロ" },
                    { 344L, "wa", 44, 3L, "ワ" },
                    { 345L, "wo", 45, 3L, "ヲ" },
                    { 346L, "n", 46, 3L, "ン" },
                    { 401L, "a", 1, 4L, "अ" },
                    { 402L, "ā", 2, 4L, "आ" },
                    { 403L, "i", 3, 4L, "इ" },
                    { 404L, "ī", 4, 4L, "ई" },
                    { 405L, "u", 5, 4L, "उ" },
                    { 406L, "ū", 6, 4L, "ऊ" },
                    { 407L, "ṛ", 7, 4L, "ऋ" },
                    { 408L, "e", 8, 4L, "ए" },
                    { 409L, "ai", 9, 4L, "ऐ" },
                    { 410L, "o", 10, 4L, "ओ" },
                    { 411L, "au", 11, 4L, "औ" },
                    { 412L, "ka", 12, 4L, "क" },
                    { 413L, "kha", 13, 4L, "ख" },
                    { 414L, "ga", 14, 4L, "ग" },
                    { 415L, "gha", 15, 4L, "घ" },
                    { 416L, "ṅa", 16, 4L, "ङ" },
                    { 417L, "ca", 17, 4L, "च" },
                    { 418L, "cha", 18, 4L, "छ" },
                    { 419L, "ja", 19, 4L, "ज" },
                    { 420L, "jha", 20, 4L, "झ" },
                    { 421L, "ña", 21, 4L, "ञ" },
                    { 422L, "ṭa", 22, 4L, "ट" },
                    { 423L, "ṭha", 23, 4L, "ठ" },
                    { 424L, "ḍa", 24, 4L, "ड" },
                    { 425L, "ḍha", 25, 4L, "ढ" },
                    { 426L, "ṇa", 26, 4L, "ण" },
                    { 427L, "ta", 27, 4L, "त" },
                    { 428L, "tha", 28, 4L, "थ" },
                    { 429L, "da", 29, 4L, "द" },
                    { 430L, "dha", 30, 4L, "ध" },
                    { 431L, "na", 31, 4L, "न" },
                    { 432L, "pa", 32, 4L, "प" },
                    { 433L, "pha", 33, 4L, "फ" },
                    { 434L, "ba", 34, 4L, "ब" },
                    { 435L, "bha", 35, 4L, "भ" },
                    { 436L, "ma", 36, 4L, "म" },
                    { 437L, "ya", 37, 4L, "य" },
                    { 438L, "ra", 38, 4L, "र" },
                    { 439L, "la", 39, 4L, "ल" },
                    { 440L, "va", 40, 4L, "व" },
                    { 441L, "śa", 41, 4L, "श" },
                    { 442L, "ṣa", 42, 4L, "ष" },
                    { 443L, "sa", 43, 4L, "स" },
                    { 444L, "ha", 44, 4L, "ह" },
                    { 501L, "alif", 1, 5L, "ا" },
                    { 502L, "bāʾ", 2, 5L, "ب" },
                    { 503L, "tāʾ", 3, 5L, "ت" },
                    { 504L, "thāʾ", 4, 5L, "ث" },
                    { 505L, "jīm", 5, 5L, "ج" },
                    { 506L, "ḥāʾ", 6, 5L, "ح" },
                    { 507L, "khāʾ", 7, 5L, "خ" },
                    { 508L, "dāl", 8, 5L, "د" },
                    { 509L, "dhāl", 9, 5L, "ذ" },
                    { 510L, "rāʾ", 10, 5L, "ر" },
                    { 511L, "zāy", 11, 5L, "ز" },
                    { 512L, "sīn", 12, 5L, "س" },
                    { 513L, "shīn", 13, 5L, "ش" },
                    { 514L, "ṣād", 14, 5L, "ص" },
                    { 515L, "ḍād", 15, 5L, "ض" },
                    { 516L, "ṭāʾ", 16, 5L, "ط" },
                    { 517L, "ẓāʾ", 17, 5L, "ظ" },
                    { 518L, "ʿayn", 18, 5L, "ع" },
                    { 519L, "ghayn", 19, 5L, "غ" },
                    { 520L, "fāʾ", 20, 5L, "ف" },
                    { 521L, "qāf", 21, 5L, "ق" },
                    { 522L, "kāf", 22, 5L, "ك" },
                    { 523L, "lām", 23, 5L, "ل" },
                    { 524L, "mīm", 24, 5L, "م" },
                    { 525L, "nūn", 25, 5L, "ن" },
                    { 526L, "hāʾ", 26, 5L, "ه" },
                    { 527L, "wāw", 27, 5L, "و" },
                    { 528L, "yāʾ", 28, 5L, "ي" },
                    { 601L, "alef", 1, 6L, "ا" },
                    { 602L, "be", 2, 6L, "ب" },
                    { 603L, "pe", 3, 6L, "پ" },
                    { 604L, "te", 4, 6L, "ت" },
                    { 605L, "se", 5, 6L, "ث" },
                    { 606L, "jim", 6, 6L, "ج" },
                    { 607L, "che", 7, 6L, "چ" },
                    { 608L, "he-ye jimi", 8, 6L, "ح" },
                    { 609L, "khe", 9, 6L, "خ" },
                    { 610L, "dal", 10, 6L, "د" },
                    { 611L, "zal", 11, 6L, "ذ" },
                    { 612L, "re", 12, 6L, "ر" },
                    { 613L, "ze", 13, 6L, "ز" },
                    { 614L, "zhe", 14, 6L, "ژ" },
                    { 615L, "sin", 15, 6L, "س" },
                    { 616L, "shin", 16, 6L, "ش" },
                    { 617L, "sad", 17, 6L, "ص" },
                    { 618L, "zad", 18, 6L, "ض" },
                    { 619L, "ta", 19, 6L, "ط" },
                    { 620L, "za", 20, 6L, "ظ" },
                    { 621L, "eyn", 21, 6L, "ع" },
                    { 622L, "gheyn", 22, 6L, "غ" },
                    { 623L, "fe", 23, 6L, "ف" },
                    { 624L, "qaf", 24, 6L, "ق" },
                    { 625L, "kaf", 25, 6L, "ک" },
                    { 626L, "gaf", 26, 6L, "گ" },
                    { 627L, "lam", 27, 6L, "ل" },
                    { 628L, "mim", 28, 6L, "م" },
                    { 629L, "nun", 29, 6L, "ن" },
                    { 630L, "vav", 30, 6L, "و" },
                    { 631L, "he", 31, 6L, "ه" },
                    { 632L, "ye", 32, 6L, "ی" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_learned_letters_letter_id",
                table: "learned_letters",
                column: "letter_id");

            migrationBuilder.CreateIndex(
                name: "ix_letter_quiz_questions_letter_id",
                table: "letter_quiz_questions",
                column: "letter_id");

            migrationBuilder.CreateIndex(
                name: "ix_letter_quiz_questions_quiz_id",
                table: "letter_quiz_questions",
                column: "quiz_id");

            migrationBuilder.CreateIndex(
                name: "ix_letter_quizzes_script_id",
                table: "letter_quizzes",
                column: "script_id");

            migrationBuilder.CreateIndex(
                name: "ix_letter_quizzes_user_id_status",
                table: "letter_quizzes",
                columns: new[] { "user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_letters_script_id_name",
                table: "letters",
                columns: new[] { "script_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scripts_language_id",
                table: "scripts",
                column: "language_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "learned_letters");

            migrationBuilder.DropTable(
                name: "letter_quiz_questions");

            migrationBuilder.DropTable(
                name: "letter_quizzes");

            migrationBuilder.DropTable(
                name: "letters");

            migrationBuilder.DropTable(
                name: "scripts");
        }
    }
}
