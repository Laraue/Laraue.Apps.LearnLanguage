using System.Text.RegularExpressions;
using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Services.Alphabet;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// Learning the letters of a language's alphabets in quizzes of their own (MIN-66).
/// </summary>
public class AlphabetTests : IntegrationTest
{
    private static readonly long JapaneseId = DefaultContextData.GetWordLanguages().GetId("ja");

    private static long ScriptId(string name) =>
        DefaultContextData.GetScripts().Scripts.Single(s => s.Name == name).Id;

    [Theory]
    [InlineData("ru", "cyrillic", 33)]
    [InlineData("ja", "hiragana", 46)]
    [InlineData("ja", "katakana", 46)]
    [InlineData("hi", "devanagari", 44)]
    [InlineData("ar", "arabic", 28)]
    [InlineData("fa", "persian", 32)]
    [InlineData("ka", "georgian", 33)]
    public void Script_HasItsLetters_WithDifferentAnswers(string language, string script, int lettersCount)
    {
        var scriptsData = DefaultContextData.GetScripts();
        var found = scriptsData.Scripts.Single(s => s.Name == script);
        Assert.Equal(DefaultContextData.GetWordLanguages().GetId(language), found.LanguageId);

        var scriptLetters = scriptsData.Letters.Where(l => l.ScriptId == found.Id).ToArray();
        Assert.Equal(lettersCount, scriptLetters.Length);
        Assert.Equal(lettersCount, scriptLetters.Select(l => l.Name).Distinct().Count());
        Assert.Equal(lettersCount, scriptLetters.Select(l => l.Text).Distinct().Count());
    }

    [Theory]
    [InlineData("ja", true)]
    [InlineData("ru", true)]
    [InlineData("ka", true)]
    [InlineData("fr", false)]
    [InlineData("zh", false)]
    public async Task QuizWindow_ShowsAlphabetButton_OnlyForLanguagesWithAnAlphabet(string language, bool expected)
    {
        using var telegramTestHost = GetTelegramTestHost();
        var languageId = DefaultContextData.GetWordLanguages().GetId(language);

        await telegramTestHost.SendUpdateAsync(Callback(new CallbackRoutePath(TelegramRoutes.CurrentQuiz)
            .WithTranslationDirection(new SelectedTranslation(languageId))));

        var buttons = Buttons(telegramTestHost.Requests().Single<EditMessageTextRequest>());
        Assert.Equal(
            expected,
            buttons.SelectMany(row => row).Contains(("🔤 Alphabet", $"ab?lt={languageId}")));
    }

    [Fact]
    public async Task AlphabetWindow_ShowsTheScriptsOfTheLanguage()
    {
        using var telegramTestHost = GetTelegramTestHost();

        await telegramTestHost.SendUpdateAsync(AlphabetCallback());

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        request.CheckMessage(
            """
            <b>🔤 Alphabet · Japanese</b>

            A letter is shown: pick how it is read. New letters come in the alphabet's order, 3 correct answers in a row to learn one.

            Hiragana: 🔷 <b>0 / 46</b> learned
            Katakana: 🔷 <b>0 / 46</b> learned
            """);

        Assert.Equal<(string, string?)[][]>(
            [
                [("📖 Hiragana", $"ab/t?sc={ScriptId("hiragana")}")],
                [("📖 Katakana", $"ab/t?sc={ScriptId("katakana")}")],
                [("← Back", $"quiz?lt={JapaneseId}")],
                [("Menu", "m")],
            ],
            Buttons(request));
    }

    [Fact]
    public async Task StartQuiz_AsksTheFirstLettersOfTheAlphabet_WithOptionsOfTheSameScript()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var hiraganaId = ScriptId("hiragana");

        await telegramTestHost.SendUpdateAsync(StartCallback(hiraganaId));

        var quiz = Assert.Single(telegramTestHost.GetFromDb(db => db.LetterQuizzes.ToArray()));
        Assert.Equal(hiraganaId, quiz.ScriptId);
        Assert.Equal(UserQuizStatus.Active, quiz.Status);

        var questions = QuestionsOf(telegramTestHost, quiz.Id);
        var letters = telegramTestHost.GetFromDb(db => db.Letters.Where(l => l.ScriptId == hiraganaId).ToArray());

        Assert.Equal(AlphabetService.QuestionsCount, questions.Length);
        Assert.Equal(
            letters.OrderBy(l => l.Order).Take(AlphabetService.QuestionsCount).Select(l => l.Id).Order(),
            questions.Select(q => q.LetterId).Order());

        var hiraganaLetterIds = letters.Select(l => l.Id).ToHashSet();
        Assert.All(questions, q =>
        {
            Assert.Equal(AlphabetService.OptionsCount, q.OptionIds.Distinct().Count());
            Assert.Contains(q.LetterId, q.OptionIds);
            Assert.All(q.OptionIds, id => Assert.Contains(id, hiraganaLetterIds));
        });

        var first = questions.First();
        var firstLetter = letters.Single(l => l.Id == first.LetterId);
        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        request.CheckMessage(
            $"""
            Question 1/10

            <b>{firstLetter.Text}</b>
            """);

        var buttons = Buttons(request);
        var expectedOptions = letters
            .Where(l => first.OptionIds.Contains(l.Id))
            .OrderBy(l => l.Order)
            .Select(l => (l.Name, (string?)$"1 ab/a?q={first.Id}&a={l.Id}"))
            .ToArray();
        Assert.Equal(expectedOptions, buttons.Take(2).SelectMany(row => row).ToArray());
        Assert.Equal<(string, string?)[][]>(
            [
                [("⏭ Skip", $"1 ab/a?q={first.Id}&a=0")],
                [("❌ Finish quiz", "1 ab/f")],
                [("← Back", "m")],
            ],
            buttons.Skip(2).ToArray());
    }

    [Fact]
    public async Task Answers_AreShownAndCounted_WithoutTouchingWordProgress()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var hiraganaId = ScriptId("hiragana");

        await telegramTestHost.SendUpdateAsync(StartCallback(hiraganaId));
        var quizId = telegramTestHost.GetFromDb(db => db.LetterQuizzes.Single()).Id;
        var questions = QuestionsOf(telegramTestHost, quizId);
        var letters = telegramTestHost.GetFromDb(db => db.Letters.ToDictionary(l => l.Id));

        // The first one wrong, the rest right.
        var wrongOption = questions[0].OptionIds.First(id => id != questions[0].LetterId);
        await telegramTestHost.SendUpdateAsync(AnswerCallback(questions[0].Id, wrongOption));

        var afterWrong = telegramTestHost.Requests().Last<EditMessageTextRequest>().Text;
        var firstLetter = letters[questions[0].LetterId];
        Assert.StartsWith($"❌ {firstLetter.Text} — {firstLetter.Name}", afterWrong);
        Assert.Contains("Question 2/10", afterWrong);

        foreach (var question in questions.Skip(1))
        {
            await telegramTestHost.SendUpdateAsync(AnswerCallback(question.Id, question.LetterId));
        }

        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.StartsWith("Quiz results", results.Text);
        Assert.Contains("✅ Correct: 9", results.Text);
        Assert.Contains("❌ Incorrect: 1", results.Text);
        Assert.Contains("🔶 Letters in progress: +9 (3 correct in a row to learn)", results.Text);
        Assert.EndsWith("Hiragana: 🔷 <b>0 / 46</b> learned", results.Text);
        Assert.Equal<(string, string?)[][]>(
            [
                [("🔤 Next round", $"1 ab/s?sc={hiraganaId}")],
                [("← Alphabet", $"ab?lt={JapaneseId}")],
                [("Menu", "m")],
            ],
            Buttons(results));

        var quiz = telegramTestHost.GetFromDb(db => db.LetterQuizzes.Single());
        Assert.Equal(UserQuizStatus.Finished, quiz.Status);
        Assert.NotNull(quiz.FinishedAt);

        var progress = telegramTestHost.GetFromDb(db => db.LearnedLetters.ToArray());
        Assert.Equal(10, progress.Length);
        Assert.Equal(0, progress.Single(p => p.LetterId == questions[0].LetterId).WinStreakCount);
        Assert.All(progress.Where(p => p.LetterId != questions[0].LetterId), p => Assert.Equal(1, p.WinStreakCount));

        // Letters are no learned words, and the leaderboard counts word answers only.
        Assert.Empty(telegramTestHost.GetFromDb(db => db.UserQuizzes.ToArray()));
        Assert.Empty(telegramTestHost.GetFromDb(db => db.UserQuizQuestions.ToArray()));
        Assert.Empty(telegramTestHost.GetFromDb(db => db.LearnedTranslations.ToArray()));
        // The day counts for the days-in-a-row achievement, so it is checked.
        Assert.NotNull(telegramTestHost.GetFromDb(db => db.Users.Single()).AchievementsCheckRequestedAt);
    }

    [Fact]
    public async Task LearnedLetters_AreRepeated_AndNewOnesFollowInOrder()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var cyrillicId = ScriptId("cyrillic");

        // Three rounds without mistakes learn the first ten letters.
        for (var round = 0; round < 3; round++)
        {
            await telegramTestHost.SendUpdateAsync(StartCallback(cyrillicId));
            var quizId = telegramTestHost.GetFromDb(db => db.LetterQuizzes.OrderByDescending(q => q.Id).First()).Id;
            foreach (var question in QuestionsOf(telegramTestHost, quizId))
            {
                await telegramTestHost.SendUpdateAsync(AnswerCallback(question.Id, question.LetterId));
            }
        }

        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>().Text;
        Assert.Contains("🔷 Letters learned: +10", results);
        Assert.EndsWith("Cyrillic: 🔷 <b>10 / 33</b> learned", results);

        await telegramTestHost.SendUpdateAsync(StartCallback(cyrillicId));
        var lastQuizId = telegramTestHost.GetFromDb(db => db.LetterQuizzes.OrderByDescending(q => q.Id).First()).Id;
        var asked = QuestionsOf(telegramTestHost, lastQuizId).Select(q => q.LetterId).ToArray();
        var byOrder = telegramTestHost.GetFromDb(db => db.Letters
            .Where(l => l.ScriptId == cyrillicId)
            .OrderBy(l => l.Order)
            .Select(l => l.Id)
            .ToArray());

        Assert.Equal(AlphabetService.QuestionsCount, asked.Length);
        Assert.Equal(AlphabetService.ReviewQuestionsCount, asked.Count(id => byOrder.Take(10).Contains(id)));
        Assert.Equal(
            byOrder.Skip(10).Take(AlphabetService.QuestionsCount - AlphabetService.ReviewQuestionsCount).Order(),
            asked.Where(id => !byOrder.Take(10).Contains(id)).Order());
    }

    [Fact]
    public async Task AlphabetWindow_ResumesTheQuiz_AndFinishSkipsTheRest()
    {
        using var telegramTestHost = GetTelegramTestHost();

        await telegramTestHost.SendUpdateAsync(StartCallback(ScriptId("katakana")));
        await telegramTestHost.SendUpdateAsync(AlphabetCallback());

        Assert.StartsWith("Question 1/10", telegramTestHost.Requests().Last<EditMessageTextRequest>().Text);

        await telegramTestHost.SendUpdateAsync(Callback(
            new CallbackRoutePath(TelegramRoutes.FinishAlphabetQuiz, RouteMethod.Post)));

        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>().Text;
        Assert.Contains("⏭ Skipped: 10", results);
        Assert.All(
            telegramTestHost.GetFromDb(db => db.LetterQuizQuestions.ToArray()),
            q => Assert.Equal(UserQuizQuestionStatus.Skipped, q.Status));
        Assert.Equal(UserQuizStatus.Finished, telegramTestHost.GetFromDb(db => db.LetterQuizzes.Single()).Status);
    }

    [Fact]
    public async Task MyProgress_ShowsTheAlphabets_AndLettersKeepTheStreak()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var hiraganaId = ScriptId("hiragana");

        await telegramTestHost.SendUpdateAsync(StartCallback(hiraganaId));
        var quizId = telegramTestHost.GetFromDb(db => db.LetterQuizzes.Single()).Id;
        foreach (var question in QuestionsOf(telegramTestHost, quizId))
        {
            await telegramTestHost.SendUpdateAsync(AnswerCallback(question.Id, question.LetterId));
        }

        await telegramTestHost.SendUpdateAsync(Callback(new CallbackRoutePath(TelegramRoutes.Stat)));

        // Only letters practised: the screen is for Japanese, not "no practice yet".
        var stats = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Japanese", stats.Text);
        Assert.Contains("🔥 Days in a row: 1", stats.Text);
        Assert.Contains(
            """
            🔤 Alphabet
            Hiragana: 🔷 <b>0 / 46</b> learned
            Katakana: 🔷 <b>0 / 46</b> learned
            """,
            stats.Text);
        Assert.Contains(
            ("🔤 Alphabet", (string?)$"ab?lt={JapaneseId}"),
            Buttons(stats).SelectMany(row => row));

        // A language without letter practice has no alphabet block.
        await telegramTestHost.SendUpdateAsync(Callback(new CallbackRoutePath(TelegramRoutes.Stat)
            .WithTranslationDirection(new SelectedTranslation(DefaultContextData.GetWordLanguages().GetId("ru")))));
        Assert.DoesNotContain("🔤", telegramTestHost.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task DictionarySync_AppliesSwappedLetterNames()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var devanagariId = ScriptId("devanagari");

        // Opens the host, which syncs the dictionary.
        await telegramTestHost.SendUpdateAsync(AlphabetCallback());

        // As if the file had the answers of the first two letters the other way round before.
        await telegramTestHost.ExecuteInDbAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync($"""
                UPDATE letters SET name = '#' || id WHERE script_id = {devanagariId} AND "order" IN (1, 2);
                UPDATE letters SET name = CASE "order" WHEN 1 THEN 'aa' ELSE 'a' END
                WHERE script_id = {devanagariId} AND "order" IN (1, 2);
                DELETE FROM dictionary_versions;
                """);
            await new DictionarySync(db, NullLogger<DictionarySync>.Instance).SyncAsync();
        });

        var names = telegramTestHost.GetFromDb(db => db.Letters
            .Where(l => l.ScriptId == devanagariId && l.Order <= 2)
            .OrderBy(l => l.Order)
            .Select(l => l.Name)
            .ToArray());
        Assert.Equal(["a", "aa"], names);
    }

    [Fact]
    public async Task ScriptWindow_ShowsTheAlphabetAsATable_WithLearnedLettersInBold()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var hiraganaId = ScriptId("hiragana");

        await telegramTestHost.SendUpdateAsync(ScriptCallback(hiraganaId));

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        Assert.StartsWith(
            "<h3>🔤 Hiragana</h3>\n<p>Hiragana: 🔷 <b>0 / 46</b> learned</p>\n<table bordered compact>",
            Html(request));
        Assert.Equal(
            [
                "あ a | い i | う u | え e | お o",
                "か ka | き ki | く ku | け ke | こ ko",
                "さ sa | し shi | す su | せ se | そ so",
                "た ta | ち chi | つ tsu | て te | と to",
                "な na | に ni | ぬ nu | ね ne | の no",
                "は ha | ひ hi | ふ fu | へ he | ほ ho",
                "ま ma | み mi | む mu | め me | も mo",
                "や ya | ゆ yu | よ yo |  | ",
                "ら ra | り ri | る ru | れ re | ろ ro",
                "わ wa | を wo |  |  | ",
                "ん n |  |  |  | ",
            ],
            Rows(request));
        Assert.Equal<(string, string?)[][]>(
            [
                [("▶️ Start quiz", $"1 ab/s?sc={hiraganaId}")],
                [("← Back", $"ab?lt={JapaneseId}")],
                [("Menu", "m")],
            ],
            Buttons(request));

        // Three rounds without mistakes learn the first ten letters.
        for (var round = 0; round < 3; round++)
        {
            await telegramTestHost.SendUpdateAsync(StartCallback(hiraganaId));
            var quizId = telegramTestHost.GetFromDb(db => db.LetterQuizzes.OrderByDescending(q => q.Id).First()).Id;
            foreach (var question in QuestionsOf(telegramTestHost, quizId))
            {
                await telegramTestHost.SendUpdateAsync(AnswerCallback(question.Id, question.LetterId));
            }
        }

        await telegramTestHost.SendUpdateAsync(ScriptCallback(hiraganaId));

        var learned = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Equal("<b>あ a</b> | <b>い i</b> | <b>う u</b> | <b>え e</b> | <b>お o</b>", Rows(learned)[0]);
        Assert.StartsWith("さ sa | し shi", Rows(learned)[2]);
        Assert.Contains("<p>Hiragana: 🔷 <b>10 / 46</b> learned</p>\n<table bordered compact>", Html(learned));
        Assert.EndsWith("</table>\n<footer>Learned letters are in bold.</footer>", Html(learned).TrimEnd());
    }

    [Fact]
    public async Task AlphabetWindow_OpensTheTable_WhenTheLanguageHasOneAlphabet()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var georgianId = DefaultContextData.GetWordLanguages().GetId("ka");

        await telegramTestHost.SendUpdateAsync(Callback(new CallbackRoutePath(TelegramRoutes.Alphabet)
            .WithTranslationDirection(new SelectedTranslation(georgianId))));

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        var html = Html(request);
        Assert.StartsWith(
            "<h3>🔤 Georgian</h3>\n<p>A letter is shown: pick how it is read. New letters come in the alphabet's order, " +
            "3 correct answers in a row to learn one.</p>\n<p>Georgian: 🔷 <b>0 / 33</b> learned</p>\n" +
            "<table bordered compact>",
            html);
        Assert.Equal("ა a | ბ b | გ g | დ d | ე e | ვ v", Rows(request)[0]);

        // Back goes to the quiz screen: the alphabet screen would open this table again.
        Assert.Equal<(string, string?)[][]>(
            [
                [("▶️ Start quiz", $"1 ab/s?sc={ScriptId("georgian")}")],
                [("← Back", $"quiz?lt={georgianId}")],
                [("Menu", "m")],
            ],
            Buttons(request));
    }

    [Fact]
    public async Task ScriptWindow_UsesRowsOfSix_WhenTheScriptHasNoRows()
    {
        using var telegramTestHost = GetTelegramTestHost();

        await telegramTestHost.SendUpdateAsync(ScriptCallback(ScriptId("cyrillic")));

        var rows = Rows(telegramTestHost.Requests().Single<EditMessageTextRequest>());
        Assert.Equal(6, rows.Length);
        Assert.Equal("А а a | Б б b | В в v | Г г g | Д д d | Е е ye", rows[0]);
        Assert.Equal("Э э e | Ю ю yu | Я я ya |  |  | ", rows[5]);
    }

    private static Update ScriptCallback(long scriptId) => Callback(new CallbackRoutePath(TelegramRoutes.AlphabetScript)
        .WithQueryParameter(ParameterNames.ScriptId, scriptId));

    private static LetterQuizQuestion[] QuestionsOf(AppTelegramTestHost telegramTestHost, long quizId) =>
        telegramTestHost.GetFromDb(db => db.LetterQuizQuestions
            .Where(q => q.QuizId == quizId)
            .OrderBy(q => q.Id)
            .ToArray());

    private static Update AlphabetCallback() => Callback(new CallbackRoutePath(TelegramRoutes.Alphabet)
        .WithTranslationDirection(new SelectedTranslation(JapaneseId)));

    private static Update StartCallback(long scriptId) => Callback(
        new CallbackRoutePath(TelegramRoutes.StartAlphabetQuiz, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.ScriptId, scriptId));

    private static Update AnswerCallback(long questionId, long letterId) => Callback(
        new CallbackRoutePath(TelegramRoutes.SelectLetterAnswer, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.QuestionId, questionId)
            .WithQueryParameter(ParameterNames.AnswerWordId, letterId));

    private static string Html(EditMessageTextRequest request)
    {
        Assert.Null(request.Text);
        return Assert.IsType<InputRichMessage>(request.RichMessage).Html!;
    }

    // Table rows as "cell | cell | …".
    private static string[] Rows(EditMessageTextRequest request) =>
        Regex.Matches(Html(request), "<tr>(.*?)</tr>")
            .Select(row => string.Join(" | ", Regex.Matches(row.Groups[1].Value, "<td[^>]*>(.*?)</td>")
                .Select(cell => cell.Groups[1].Value)))
            .ToArray();

    private static (string, string?)[][] Buttons(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard
            .Select(row => row.Select(b => (b.Text, b.CallbackData)).ToArray())
            .ToArray();

    private static Update Callback(CallbackRoutePath route) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            From = DefaultUser,
            Data = route,
            Message = new Message { Id = 1 },
        },
    };
}
