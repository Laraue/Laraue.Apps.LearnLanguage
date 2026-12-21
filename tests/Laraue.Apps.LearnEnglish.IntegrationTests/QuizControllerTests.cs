using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Xunit;
using User = Laraue.Apps.LearnLanguage.DataAccess.Entities.User;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

public class QuizControllerTests : IntegrationTest
{
    [Fact]
    public async Task CurrentQuiz_ShouldAskLanguagePair_WhenItIsNotSetInSettings()
    {
        using var telegramTestHost = GetTelegramTestHost();

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = DefaultUser,
                Data = TelegramRoutes.CurrentQuiz,
                Message = new Message
                {
                    Id = 1
                }
            }
        });

        const string excepted =
"""
<b>🎯 New Quiz</b>

💡 Set a default pair in ⚙️ Settings to skip this step next time.
""";

        var request = telegramTestHost
            .Requests()
            .Single<EditMessageTextRequest>();
        
        request.CheckMessage(excepted);
        request.CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("Arabic → English", "quiz?lt=10"))
                .HasButtonsRow(new ButtonAssert("Chinese → English", "quiz?lt=7"))
                .HasButtonsRow(new ButtonAssert("French → English", "quiz?lt=3"))
                .HasButtonsRow(new ButtonAssert("Georgian → English", "quiz?lt=12"))
                .HasButtonsRow(new ButtonAssert("German → English", "quiz?lt=6"))
                .HasButtonsRow(new ButtonAssert("Hindi → English", "quiz?lt=8"))
                .HasButtonsRow(new ButtonAssert("Japanese → English", "quiz?lt=4"))
                .HasButtonsRow(new ButtonAssert("Persian → English", "quiz?lt=11"))
                .HasButtonsRow(new ButtonAssert("Russian → English", "quiz?lt=2"))
                .HasButtonsRow(new ButtonAssert("Spanish → English", "quiz?lt=5"))
                .HasButtonsRow(new ButtonAssert("Uzbek → English", "quiz?lt=9"))
                .HasButtonsRow(new ButtonAssert("← Back", "m"))
                .HasButtonsRow(new ButtonAssert("Menu", "m")));
    }
    
    [Fact]
    public async Task CurrentQuiz_ShouldNameAndSortPairsInTheInterfaceLanguage()
    {
        using var telegramTestHost = GetTelegramTestHost();
        // Without a default pair, so the pairs are listed.
        telegramTestHost.InsertIntoDb(new User { TelegramId = DefaultUser.Id, TelegramLanguageCode = "ru" });

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = new global::Telegram.Bot.Types.User { Id = DefaultUser.Id, Username = DefaultUser.Username, LanguageCode = "ru" },
                Data = TelegramRoutes.CurrentQuiz,
                Message = new Message { Id = 1 },
            },
        });

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        request.CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("Арабский → Английский", "quiz?lt=10"))
                .HasButtonsRow(new ButtonAssert("Грузинский → Английский", "quiz?lt=12"))
                .HasButtonsRow(new ButtonAssert("Испанский → Английский", "quiz?lt=5"))
                .HasButtonsRow(new ButtonAssert("Китайский → Английский", "quiz?lt=7"))
                .HasButtonsRow(new ButtonAssert("Немецкий → Английский", "quiz?lt=6"))
                .HasButtonsRow(new ButtonAssert("Персидский → Английский", "quiz?lt=11"))
                .HasButtonsRow(new ButtonAssert("Русский → Английский", "quiz?lt=2"))
                .HasButtonsRow(new ButtonAssert("Узбекский → Английский", "quiz?lt=9"))
                .HasButtonsRow(new ButtonAssert("Французский → Английский", "quiz?lt=3"))
                .HasButtonsRow(new ButtonAssert("Хинди → Английский", "quiz?lt=8"))
                .HasButtonsRow(new ButtonAssert("Японский → Английский", "quiz?lt=4"))
                .HasButtonsRow(new ButtonAssert("← Назад", "m"))
                .HasButtonsRow(new ButtonAssert("Меню", "m")));
    }

    [Fact]
    public async Task CurrentQuiz_ShouldOpenStartWindow_WhenLanguageSetInSettings()
    {
        using var telegramTestHost = GetTelegramTestHost();
        telegramTestHost.InsertIntoDb(new User
        {
            TelegramId = DefaultUser.Id,
            LanguageToLearnId = DefaultContextData.GetWordLanguages().GetId("ru")
        });

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = DefaultUser,
                Data = TelegramRoutes.CurrentQuiz,
                Message = new Message
                {
                    Id = 1
                }
            }
        });

        var request = telegramTestHost
            .Requests()
            .Single<EditMessageTextRequest>();
        
        request.CheckMessage(
"""
<b>🎯 Quiz is ready</b>

Language: <b>Russian → English</b>
Topics: <b>All</b>
CEFR Levels: <b>All (A1-C1)</b>
Questions: <b>10</b>

Your progress for these settings
✅ Correct: <b>0</b>
❌ Incorrect: <b>0</b>
⏭ Skipped: <b>0</b>
🔷 Learned: <b>0 / 5947</b> meanings
""");
    }
    
    [Fact]
    public async Task StartQuiz_ShouldStartQuizAndPrintFirstQuestion_Always()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = DefaultUser,
                Data = new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
                    .WithTranslationDirection(new SelectedTranslation(ruLanguageId)),
                Message = new Message
                {
                    Id = 1
                }
            }
        });

        var request = telegramTestHost
            .Requests()
            .Single<EditMessageTextRequest>();

        var firstQuestionOfQuiz = telegramTestHost.GetFromDb(db => db
            .UserQuizQuestions
            .OrderBy(q => q.Id)
            .First());

        var questionId = firstQuestionOfQuiz.Id;
        
        request.CheckMessage(
            """
            Question 1/10
            
            <b>один</b>
            indefinite article · A1
            """);
        
        request.CheckButtonsSequentially(buttons => 
            buttons
                .HasButtonsRow(
                    new ButtonAssert("A", $"1 sa?q={questionId}&a=1"),
                    new ButtonAssert("Abandon", $"1 sa?q={questionId}&a=2"))
                .HasButtonsRow(
                    new ButtonAssert("Ability", $"1 sa?q={questionId}&a=3"),
                    new ButtonAssert("Able", $"1 sa?q={questionId}&a=4"))
                .HasButtonsRow(new ButtonAssert("⏭ Skip", $"1 sa?q={questionId}&a=0"))
                .HasButtonsRow(new ButtonAssert("❌ Finish quiz", "1 fq"))
                .HasButtonsRow(new ButtonAssert("← Back", "m"))
            );

        var quiz = Assert.Single(telegramTestHost.GetFromDb(x => x.UserQuizzes.ToArray()));
        Assert.Equal(ruLanguageId, quiz.LanguageId);
        Assert.Null(quiz.FinishedAt);

        var quizQuestions = telegramTestHost.GetFromDb(x => x.UserQuizQuestions.ToArray());
        Assert.Equal(10, quizQuestions.Length);
        Assert.All(quizQuestions, q => Assert.Equal(4, q.OptionIds.Length));
    }

    [Fact]
    public async Task CurrentQuiz_ShouldOfferOtherPractisedPairs_AndKeepTheDefault()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var languages = DefaultContextData.GetWordLanguages();
        var kaId = languages.GetId("ka");
        var ruId = languages.GetId("ru");
        var userId = InsertUser(telegramTestHost, kaId);
        // ru through a word quiz, ka through a letter quiz of its alphabet; fr is never practised.
        InsertWordQuiz(telegramTestHost, userId, ruId);
        InsertLetterQuiz(telegramTestHost, userId, kaId);

        await SendCallbackAsync(telegramTestHost, TelegramRoutes.CurrentQuiz);

        telegramTestHost.Requests().Single<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("🎯 Start Quiz", "1 sq?lt=12"))
                .HasButtonsRow(new ButtonAssert("🔄 Translation direction", "1 qd?dr=1&lt=12"))
                .HasButtonsRow(new ButtonAssert("🔁 Russian → English", "quiz?lt=2"))
                .HasButtonsRow(new ButtonAssert("⚙️ Quiz settings", "qa?lt=12"))
                .HasButtonsRow(new ButtonAssert("← Back", "m")));

        await SendCallbackAsync(telegramTestHost, "qa?lt=12");

        telegramTestHost.Requests().Last<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(
                    new ButtonAssert("🏷 Topics", "ts?lt=12"),
                    new ButtonAssert("🎓 CEFR Levels", "cs?lt=12"))
                .HasButtonsRow(new ButtonAssert("Show definitions", "1 qm?e=true&lt=12"))
                .HasButtonsRow(new ButtonAssert("🌐 Other languages…", "quiz/pairs?lt=12"))
                .HasButtonsRow(new ButtonAssert("← Back", "quiz?lt=12")));

        await SendCallbackAsync(telegramTestHost, "quiz?lt=2");

        var ruScreen = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Language: <b>Russian → English</b>", ruScreen.Text);
        ruScreen.CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("🎯 Start Quiz", "1 sq?lt=2"))
                .HasButtonsRow(new ButtonAssert("🔄 Translation direction", "1 qd?dr=1&lt=2"))
                .HasButtonsRow(new ButtonAssert("🔁 Georgian → English", "quiz?lt=12"))
                .HasButtonsRow(new ButtonAssert("⚙️ Quiz settings", "qa?lt=2"))
                .HasButtonsRow(new ButtonAssert("← Back", "m")));

        await SendCallbackAsync(telegramTestHost, "qa?lt=2");

        telegramTestHost.Requests().Last<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(
                    new ButtonAssert("🏷 Topics", "ts?lt=2"),
                    new ButtonAssert("🎓 CEFR Levels", "cs?lt=2"))
                .HasButtonsRow(new ButtonAssert("Show definitions", "1 qm?e=true&lt=2"))
                .HasButtonsRow(new ButtonAssert("🌐 Other languages…", "quiz/pairs?lt=2"))
                .HasButtonsRow(new ButtonAssert("← Back", "quiz?lt=2")));

        var user = telegramTestHost.GetFromDb(db => db.Users.Single(u => u.Id == userId));
        Assert.Equal(kaId, user.LanguageToLearnId);
    }

    [Fact]
    public async Task CurrentQuiz_ShouldOfferNoSwitch_WhenOnePairIsPractised()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var frId = DefaultContextData.GetWordLanguages().GetId("fr");
        var userId = InsertUser(telegramTestHost, frId);
        InsertWordQuiz(telegramTestHost, userId, frId);

        await SendCallbackAsync(telegramTestHost, TelegramRoutes.CurrentQuiz);

        telegramTestHost.Requests().Single<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("🎯 Start Quiz", "1 sq?lt=3"))
                .HasButtonsRow(new ButtonAssert("🔄 Translation direction", "1 qd?dr=1&lt=3"))
                .HasButtonsRow(new ButtonAssert("⚙️ Quiz settings", "qa?lt=3"))
                .HasButtonsRow(new ButtonAssert("← Back", "m")));

        await SendCallbackAsync(telegramTestHost, "qa?lt=3");

        // French has no alphabet and there is no other practised pair.
        telegramTestHost.Requests().Last<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(
                    new ButtonAssert("🏷 Topics", "ts?lt=3"),
                    new ButtonAssert("🎓 CEFR Levels", "cs?lt=3"))
                .HasButtonsRow(new ButtonAssert("Show definitions", "1 qm?e=true&lt=3"))
                .HasButtonsRow(new ButtonAssert("🌐 Other languages…", "quiz/pairs?lt=3"))
                .HasButtonsRow(new ButtonAssert("← Back", "quiz?lt=3")));
    }

    [Fact]
    public async Task OtherLanguages_ShouldListPairsWithPractisedFirst_EvenWithADefault()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var languages = DefaultContextData.GetWordLanguages();
        var userId = InsertUser(telegramTestHost, languages.GetId("ru"));
        InsertWordQuiz(telegramTestHost, userId, languages.GetId("ru"));
        InsertWordQuiz(telegramTestHost, userId, languages.GetId("ja"));

        await SendCallbackAsync(telegramTestHost, $"{TelegramRoutes.QuizLanguagePairs}?lt=2");

        telegramTestHost.Requests().Single<EditMessageTextRequest>().CheckButtonsSequentially(assert =>
            assert
                .HasButtonsRow(new ButtonAssert("Japanese → English", "quiz?lt=4"))
                .HasButtonsRow(new ButtonAssert("Russian → English", "quiz?lt=2"))
                .HasButtonsRow(new ButtonAssert("Arabic → English", "quiz?lt=10"))
                .HasButtonsRow(new ButtonAssert("Chinese → English", "quiz?lt=7"))
                .HasButtonsRow(new ButtonAssert("French → English", "quiz?lt=3"))
                .HasButtonsRow(new ButtonAssert("Georgian → English", "quiz?lt=12"))
                .HasButtonsRow(new ButtonAssert("German → English", "quiz?lt=6"))
                .HasButtonsRow(new ButtonAssert("Hindi → English", "quiz?lt=8"))
                .HasButtonsRow(new ButtonAssert("Persian → English", "quiz?lt=11"))
                .HasButtonsRow(new ButtonAssert("Spanish → English", "quiz?lt=5"))
                .HasButtonsRow(new ButtonAssert("Uzbek → English", "quiz?lt=9"))
                .HasButtonsRow(new ButtonAssert("← Back", "qa?lt=2"))
                .HasButtonsRow(new ButtonAssert("Menu", "m")));
    }

    [Fact]
    public async Task CurrentQuiz_ShouldListPractisedPairsFirst_WithoutADefault()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var userId = InsertUser(telegramTestHost, languageToLearnId: null);
        InsertWordQuiz(telegramTestHost, userId, DefaultContextData.GetWordLanguages().GetId("uz"));

        await SendCallbackAsync(telegramTestHost, TelegramRoutes.CurrentQuiz);

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        var firstButton = request.ReplyMarkup!.InlineKeyboard.First().Single();
        Assert.Equal("Uzbek → English", firstButton.Text);
        Assert.Equal("quiz?lt=9", firstButton.CallbackData);
    }

    private static Guid InsertUser(AppTelegramTestHost telegramTestHost, long? languageToLearnId)
    {
        telegramTestHost.InsertIntoDb(new User
        {
            TelegramId = DefaultUser.Id,
            LanguageToLearnId = languageToLearnId,
        });

        return telegramTestHost.GetFromDb(db => db.Users.Single(u => u.TelegramId == DefaultUser.Id)).Id;
    }

    private static void InsertWordQuiz(AppTelegramTestHost telegramTestHost, Guid userId, long languageId)
    {
        telegramTestHost.InsertIntoDb(new UserQuiz
        {
            UserId = userId,
            LanguageId = languageId,
            Status = UserQuizStatus.Finished,
            CreatedAt = DateTime.UtcNow,
            FinishedAt = DateTime.UtcNow,
        });
    }

    private static void InsertLetterQuiz(AppTelegramTestHost telegramTestHost, Guid userId, long languageId)
    {
        telegramTestHost.InsertIntoDb(new LetterQuiz
        {
            UserId = userId,
            ScriptId = DefaultContextData.GetScripts().Scripts.First(s => s.LanguageId == languageId).Id,
            Status = UserQuizStatus.Finished,
            CreatedAt = DateTime.UtcNow,
            FinishedAt = DateTime.UtcNow,
        });
    }

    private static Task SendCallbackAsync(AppTelegramTestHost telegramTestHost, string data)
    {
        return telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = DefaultUser,
                Data = data,
                Message = new Message { Id = 1 },
            },
        });
    }
}
