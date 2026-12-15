using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using Xunit;
using User = Laraue.Apps.LearnLanguage.DataAccess.Entities.User;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The path of a new user from /start to the first question (MIN-29).
/// </summary>
public class FirstQuizTests : IntegrationTest
{
    [Fact]
    public async Task Start_ShouldOfferFirstQuizInTelegramLanguage_ForNewUser()
    {
        using var telegramTestHost = GetTelegramTestHost();
        await telegramTestHost.SendUpdateAsync(StartMessage(languageCode: "de-AT"));

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        var germanId = DefaultContextData.GetWordLanguages().GetId("de");
        Assert.Equal(germanId, user.LanguageToLearnId);

        var request = telegramTestHost.Requests().Single<SendMessageRequest>();
        Assert.Equal<(string, string?)[][]>(
            [
                [("▶️ Start: 6 easy words", $"1 sfq?lt={germanId}")],
                [("Menu", "m")],
            ],
            Buttons(request));
    }

    [Theory]
    [InlineData("uz", "uz")]
    [InlineData("ar", "ar")]
    [InlineData("fa-IR", "fa")]
    [InlineData("ka", "ka")]
    public async Task Start_ShouldOfferFirstQuiz_ForUzbekArabicAndPersianSpeakers(string languageCode, string pair)
    {
        using var telegramTestHost = GetTelegramTestHost();
        await telegramTestHost.SendUpdateAsync(StartMessage(languageCode));

        var pairId = DefaultContextData.GetWordLanguages().GetId(pair);
        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Equal(pairId, user.LanguageToLearnId);

        var request = telegramTestHost.Requests().Single<SendMessageRequest>();
        Assert.Equal($"1 sfq?lt={pairId}", Buttons(request)[0][0].Item2);

        // The first quiz has enough A1 words in the new pair (MIN-36).
        await telegramTestHost.SendUpdateAsync(StartFirstQuizCallback(pairId));
        var questions = telegramTestHost.GetFromDb(db => db.UserQuizQuestions.ToArray());
        Assert.Equal(QuizService.FirstQuizQuestionsCount, questions.Length);
    }

    [Fact]
    public async Task Start_ShouldAskLanguageForFirstQuiz_WhenTelegramLanguageIsEnglish()
    {
        using var telegramTestHost = GetTelegramTestHost();
        await telegramTestHost.SendUpdateAsync(StartMessage(languageCode: "en"));

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Null(user.LanguageToLearnId);

        var request = telegramTestHost.Requests().Single<SendMessageRequest>();
        Assert.Equal<(string, string?)[][]>(
            [
                [("Arabic → English", "1 sfq?lt=10")],
                [("Chinese → English", "1 sfq?lt=7")],
                [("French → English", "1 sfq?lt=3")],
                [("Georgian → English", "1 sfq?lt=12")],
                [("German → English", "1 sfq?lt=6")],
                [("Hindi → English", "1 sfq?lt=8")],
                [("Japanese → English", "1 sfq?lt=4")],
                [("Persian → English", "1 sfq?lt=11")],
                [("Russian → English", "1 sfq?lt=2")],
                [("Spanish → English", "1 sfq?lt=5")],
                [("Uzbek → English", "1 sfq?lt=9")],
                [("Menu", "m")],
            ],
            Buttons(request));
    }

    [Fact]
    public async Task Start_ShouldShowMenu_WhenUserHadQuizzes()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var user = new User { TelegramId = DefaultUser.Id, GlobalUserId = Guid.NewGuid() };
        telegramTestHost.InsertIntoDb(user);
        telegramTestHost.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = DefaultContextData.GetWordLanguages().GetId("ru"),
            Status = UserQuizStatus.Finished,
            CreatedAt = DateTime.UtcNow,
        });

        await telegramTestHost.SendUpdateAsync(StartMessage(languageCode: null));

        var request = telegramTestHost.Requests().Single<SendMessageRequest>();
        Assert.Equal<(string, string?)[][]>(
            [
                [("🎯 New Quiz", "quiz")],
                // The pair of the latest quiz has an alphabet, so the other modes are offered.
                [("🧩 Other modes", "om")],
                [("📈 Results", "rs")],
                [("⚙️ Settings", "s")],
            ],
            Buttons(request));
    }

    [Fact]
    public async Task StartFirstQuiz_ShouldSaveLanguageAndShowShortEasyQuiz()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");

        await telegramTestHost.SendUpdateAsync(StartFirstQuizCallback(ruLanguageId));

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Equal(ruLanguageId, user.LanguageToLearnId);

        var request = telegramTestHost.Requests().Single<EditMessageTextRequest>();
        Assert.StartsWith("Question 1/6", request.Text);

        var questions = telegramTestHost.GetFromDb(db => db.UserQuizQuestions
            .Include(q => q.Word)
            .ToArray());
        Assert.Equal(QuizService.FirstQuizQuestionsCount, questions.Length);
        Assert.All(questions, q => Assert.Equal(4, q.OptionIds.Length));
        var a1Id = DefaultContextData.CefrLevels.GetId("A1");
        Assert.All(questions, q => Assert.Equal(a1Id, q.Word.CefrLevelId));
    }

    [Fact]
    public async Task StartFirstQuiz_ShouldUseWordsOtherUsersHaveMet()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");
        var a1Id = DefaultContextData.CefrLevels.GetId("A1");

        // Another user has met the first A1 word. It is still new for this user.
        var firstA1WordId = telegramTestHost.GetFromDb(db => db.Words
            .Where(w => w.CefrLevelId == a1Id)
            .OrderBy(w => w.Id)
            .Select(w => new { w.Id })
            .First()).Id;
        var otherUser = new User { TelegramId = 999, GlobalUserId = Guid.NewGuid() };
        telegramTestHost.InsertIntoDb(otherUser);
        telegramTestHost.InsertIntoDb(new LearnedTranslation
        {
            UserId = otherUser.Id,
            WordId = firstA1WordId,
            LanguageId = ruLanguageId,
            WinStreakCount = 1,
        });

        await telegramTestHost.SendUpdateAsync(StartFirstQuizCallback(ruLanguageId));

        var questionWordIds = telegramTestHost.GetFromDb(db => db.UserQuizQuestions
            .Where(q => q.Quiz.User.TelegramId == DefaultUser.Id)
            .Select(q => q.WordId)
            .ToArray());
        Assert.Contains(firstA1WordId, questionWordIds);
    }

    [Fact]
    public async Task FirstQuizResults_ShouldShowWordsInProgress()
    {
        using var telegramTestHost = GetTelegramTestHost();

        await FinishFirstQuizAsync(telegramTestHost);

        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Quiz results", results.Text);
        Assert.Contains(
            "🔶 +6 words in progress (3 correct in a row to learn)",
            results.Text);
    }

    [Fact]
    public async Task FirstQuizResults_ShouldTurnDailyReminderOnByDefault()
    {
        using var telegramTestHost = GetTelegramTestHost();

        var before = TimeOnly.FromDateTime(DateTime.UtcNow);
        await FinishFirstQuizAsync(telegramTestHost);

        // The reminder is on from the first quiz, at the time of day of the quiz, and marked as the bot's choice
        // (MIN-81).
        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.NotNull(user.ReminderTime);
        Assert.InRange(user.ReminderTime.Value, before, TimeOnly.FromDateTime(DateTime.UtcNow));

        // The results say so, and no longer offer the button.
        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains(
            $"🔔 Tomorrow around {user.ReminderTime.Value:HH:mm} UTC I'll remind you to practice",
            results.Text);
        Assert.DoesNotContain(
            ((InlineKeyboardMarkup)results.ReplyMarkup!).InlineKeyboard.SelectMany(row => row),
            button => button.CallbackData == "1 s/rem?e=true");
    }

    [Fact]
    public async Task FirstQuizResults_ShouldKeepTheReminderTheUserChose()
    {
        using var telegramTestHost = GetTelegramTestHost();
        telegramTestHost.InsertIntoDb(new User
        {
            TelegramId = DefaultUser.Id,
            GlobalUserId = Guid.NewGuid(),
            ReminderTime = new TimeOnly(7, 30),
        });

        await FinishFirstQuizAsync(telegramTestHost);

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Equal(new TimeOnly(7, 30), user.ReminderTime);
        Assert.DoesNotContain("Tomorrow around", telegramTestHost.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task SecondQuizResults_ShouldNotChangeTheReminder()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");
        await FinishFirstQuizAsync(telegramTestHost);
        var afterFirst = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));

        await telegramTestHost.SendUpdateAsync(Callback(
            new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
                .WithTranslationDirection(new SelectedTranslation(ruLanguageId))));
        await AnswerNewQuestionsAsync(telegramTestHost);

        var results = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Quiz results", results.Text);
        Assert.DoesNotContain("Tomorrow around", results.Text);

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Equal(afterFirst.ReminderTime, user.ReminderTime);
    }

    [Fact]
    public async Task CorrectAnswer_ShouldShowTranscriptionAndLevel_LikeAWrongOne()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");
        await telegramTestHost.SendUpdateAsync(StartFirstQuizCallback(ruLanguageId));
        var question = telegramTestHost.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());

        await telegramTestHost.SendUpdateAsync(Callback(
            new CallbackRoutePath(TelegramRoutes.SelectQuizAnswer, RouteMethod.Post)
                .WithQueryParameter(ParameterNames.QuestionId, question.Id)
                .WithQueryParameter(ParameterNames.AnswerWordId, question.WordId)));

        var text = telegramTestHost.Requests().Last<EditMessageTextRequest>().Text;
        var lines = text.Split('\n');
        Assert.StartsWith("✅ ", lines[0]);
        // The line under the answer: [transcription] part of speech · level.
        Assert.Matches(@"^\[.*\] .+ · [ABC][12]$", lines[1]);
    }

    private async Task FinishFirstQuizAsync(AppTelegramTestHost telegramTestHost)
    {
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");

        await telegramTestHost.SendUpdateAsync(StartFirstQuizCallback(ruLanguageId));
        await AnswerNewQuestionsAsync(telegramTestHost);
    }

    private static async Task AnswerNewQuestionsAsync(AppTelegramTestHost telegramTestHost)
    {
        var questions = telegramTestHost.GetFromDb(db => db.UserQuizQuestions
            .Where(q => q.Status == UserQuizQuestionStatus.New)
            .OrderBy(q => q.Id)
            .ToArray());
        foreach (var question in questions)
        {
            await telegramTestHost.SendUpdateAsync(Callback(
                new CallbackRoutePath(TelegramRoutes.SelectQuizAnswer, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.QuestionId, question.Id)
                    .WithQueryParameter(ParameterNames.AnswerWordId, question.WordId)));
        }
    }

    [Fact]
    public async Task RemindersSetting_ShouldTurnDailyReminderOnAndOff()
    {
        using var telegramTestHost = GetTelegramTestHost();
        telegramTestHost.InsertIntoDb(new User
        {
            TelegramId = DefaultUser.Id,
            GlobalUserId = Guid.NewGuid(),
            BotBlockedAt = DateTime.UtcNow.AddDays(-1),
        });

        var before = TimeOnly.FromDateTime(DateTime.UtcNow);
        await telegramTestHost.SendUpdateAsync(Callback(
            new CallbackRoutePath(TelegramRoutes.RemindersSettings, RouteMethod.Post)
                .WithQueryParameter(ParameterNames.Enable, true)));

        var user = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.NotNull(user.ReminderTime);
        Assert.InRange(user.ReminderTime.Value, before, TimeOnly.FromDateTime(DateTime.UtcNow));
        Assert.Null(user.BotBlockedAt);

        var settings = telegramTestHost.Requests().Last<EditMessageTextRequest>();
        Assert.Contains($"🔔 Daily reminder: <b>on, around {user.ReminderTime.Value:HH:mm} UTC</b>", settings.Text);

        await telegramTestHost.SendUpdateAsync(Callback(
            new CallbackRoutePath(TelegramRoutes.RemindersSettings, RouteMethod.Post)
                .WithQueryParameter(ParameterNames.Enable, false)));

        var turnedOff = Assert.Single(telegramTestHost.GetFromDb(db => db.Users.ToArray()));
        Assert.Null(turnedOff.ReminderTime);
        Assert.Contains(
            "🔔 Daily reminder: <b>off</b>",
            telegramTestHost.Requests().Last<EditMessageTextRequest>().Text);
    }

    private static (string, string?)[][] Buttons(SendMessageRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard
            .Select(row => row.Select(b => (b.Text, b.CallbackData)).ToArray())
            .ToArray();

    private static Update StartMessage(string? languageCode) => new()
    {
        Message = new Message
        {
            Text = "/start",
            From = new global::Telegram.Bot.Types.User
            {
                Id = DefaultUser.Id,
                Username = DefaultUser.Username,
                LanguageCode = languageCode,
            },
            Chat = new Chat
            {
                Id = DefaultUser.Id,
                Type = ChatType.Private,
            },
        },
    };

    private static Update StartFirstQuizCallback(long languageToLearnId) => Callback(
        new CallbackRoutePath(TelegramRoutes.StartFirstQuiz, RouteMethod.Post)
            .WithTranslationDirection(new SelectedTranslation(languageToLearnId)));

    private static Update Callback(CallbackRoutePath route) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            From = DefaultUser,
            Data = route,
            Message = new Message
            {
                Id = 1,
            },
        },
    };
}
