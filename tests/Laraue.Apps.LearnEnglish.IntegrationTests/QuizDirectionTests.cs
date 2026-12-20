using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Xunit;
using TelegramUser = Telegram.Bot.Types.User;
using User = Laraue.Apps.LearnLanguage.DataAccess.Entities.User;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// A pair is learned from English or into English (LAN-59). Only the question and the options change, the progress is
/// shared.
/// </summary>
public class QuizDirectionTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");
    private static readonly long De = DefaultContextData.GetWordLanguages().GetId("de");

    [Fact]
    public async Task QuizReady_ShouldShowTheDirection_OfferTheSwitch_AndTheAdditionalScreen()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback($"quiz?lt={Ru}"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Russian → English", request.Text);
        Assert.Contains(Buttons(request), b => b.Text == "🔄 Translation direction"
                                              && b.CallbackData == Switch(Ru, LearningDirection.EnglishToLanguage));
        Assert.Contains(Buttons(request), b => b.Text == "⚙️ Quiz settings" && b.CallbackData == $"qa?lt={Ru}");
        // The other pairs are here, where a quiz starts (LAN-65); topics and CEFR levels are on the settings screen.
        Assert.Contains(Buttons(request), b => b.Text == "🌐 Other languages…" && b.CallbackData == $"quiz/pairs?lt={Ru}");
        Assert.DoesNotContain(Buttons(request), b => b.Text.Contains("Topics") || b.Text.Contains("Alphabet"));
    }

    [Fact]
    public async Task Additional_ShouldOfferTopicsAndCefrLevels_WithoutTheDirectionSwitch()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback($"qa?lt={Ru}"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Russian → English", request.Text);
        Assert.Contains(Buttons(request), b => b.Text == "🏷 Topics" && b.CallbackData == $"ts?lt={Ru}");
        Assert.Contains(Buttons(request), b => b.Text == "🎓 CEFR Levels" && b.CallbackData == $"cs?lt={Ru}");
        Assert.DoesNotContain(Buttons(request), b => b.Text == "🔄 Translation direction");
        Assert.Contains(Buttons(request), b => b.CallbackData == $"quiz?lt={Ru}");
    }

    [Fact]
    public async Task TopicsAndCefrLevels_ShouldGoBackToTheAdditionalScreen()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));
        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()), b => b.CallbackData == $"qa?lt={Ru}");

        await host.SendUpdateAsync(Callback($"cs?lt={Ru}"));
        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()), b => b.CallbackData == $"qa?lt={Ru}");
    }

    [Fact]
    public async Task Additional_ShouldOpenTheQuiz_WhenAQuizIsActive()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        await host.SendUpdateAsync(Callback($"qa?lt={Ru}"));

        Assert.Contains("Question 1/10", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task ChangeDirection_ShouldSaveItForTheSelectedPairOnly()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);

        await host.SendUpdateAsync(Callback(Switch(Ru, LearningDirection.EnglishToLanguage)));

        var saved = Assert.Single(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        Assert.Equal((user.Id, Ru, LearningDirection.EnglishToLanguage), (saved.UserId, saved.LanguageId, saved.Direction));

        var request = host.Requests().Last<EditMessageTextRequest>();
        // The quiz screen is shown again, with the switch back.
        Assert.Contains("English → Russian", request.Text);
        Assert.Contains(Buttons(request), b => b.CallbackData == Switch(Ru, LearningDirection.LanguageToEnglish));
        Assert.Contains(Buttons(request), b => b.CallbackData == $"sq?lt={Ru}" || b.CallbackData == $"1 sq?lt={Ru}");

        // The other pair keeps the default.
        await host.SendUpdateAsync(Callback($"quiz?lt={De}"));
        Assert.Contains("German → English", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task PairLists_ShouldWriteThePairInTheSavedDirection()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id, LanguageId = Ru, Status = UserQuizStatus.Finished, CreatedAt = DateTime.UtcNow,
        });
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id, LanguageId = De, Status = UserQuizStatus.Finished, CreatedAt = DateTime.UtcNow,
        });
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = De, Direction = LearningDirection.EnglishToLanguage,
        });

        // The other pairs of the quiz screen, the list of all pairs: a pair with a saved direction is written so,
        // the rest in the default one.
        await host.SendUpdateAsync(Callback($"quiz?lt={Ru}"));
        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()),
            b => b.Text == "🔁 English → German" && b.CallbackData == $"quiz?lt={De}");

        await host.SendUpdateAsync(Callback("quiz/pairs"));
        var pairs = Buttons(host.Requests().Last<EditMessageTextRequest>()).Select(b => b.Text).ToArray();
        Assert.Contains("English → German", pairs);
        Assert.Contains("French → English", pairs);
    }

    [Fact]
    public async Task ChangeDirection_ShouldSwitchBack()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(Switch(Ru, LearningDirection.EnglishToLanguage)));

        await host.SendUpdateAsync(Callback(Switch(Ru, LearningDirection.LanguageToEnglish)));

        var saved = Assert.Single(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        Assert.Equal(LearningDirection.LanguageToEnglish, saved.Direction);
        Assert.Contains("Russian → English", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task ChangeDirection_ShouldBeIgnored_WhileAQuizIsActive()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        await host.SendUpdateAsync(Callback(Switch(Ru, LearningDirection.LanguageToEnglish)));

        Assert.Empty(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        // The quiz question is shown again, in the direction it started.
        Assert.Contains("Question 1/10", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task StartQuiz_ShouldAskTheTranslationAndOfferEnglishWords_InReverse()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.LanguageToEnglish,
        });

        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        var question = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var translation = host.GetFromDb(db => db.Translations
            .Single(t => t.WordId == question.WordId && t.LanguageId == Ru).Text);
        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains($"<b>{translation}</b>", request.Text);

        var expectedOptions = host.GetFromDb(db => db.Words
                .Where(w => question.OptionIds.Contains(w.Id))
                .Select(w => w.Text)
                .ToArray())
            .Select(t => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(t))
            .Order()
            .ToArray();
        var options = Buttons(request)
            .Where(b => b.CallbackData!.StartsWith("1 sa?") && !b.CallbackData.EndsWith("a=0"))
            .ToArray();
        Assert.Equal(expectedOptions, options.Select(b => b.Text).Order().ToArray());
        // The option still carries the word id, as in the other direction.
        Assert.All(options, b => Assert.Contains(
            long.Parse(b.CallbackData![(b.CallbackData!.LastIndexOf("a=", StringComparison.Ordinal) + 2)..]),
            question.OptionIds));
    }

    [Fact]
    public async Task Options_ShouldNotShareTheQuestionTranslation_InReverse()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.LanguageToEnglish,
        });

        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        // Two English words with one translation would make two options right.
        var questions = host.GetFromDb(db => db.UserQuizQuestions.ToArray());
        var translations = host.GetFromDb(db => db.Translations
            .Where(t => t.LanguageId == Ru)
            .ToDictionary(t => t.WordId, t => t.Text));
        Assert.All(questions, q =>
        {
            var texts = q.OptionIds.Select(id => translations[id]).ToArray();
            Assert.Equal(texts.Length, texts.Distinct().Count());
        });
    }

    [Fact]
    public async Task Answer_ShouldShowTheTranslationFirst_AndKeepTheProgressShared_InReverse()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.LanguageToEnglish,
        });
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));
        var question = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var word = host.GetFromDb(db => db.Words.Single(w => w.Id == question.WordId).Text);
        var translation = host.GetFromDb(db => db.Translations
            .Single(t => t.WordId == question.WordId && t.LanguageId == Ru).Text);

        await host.SendUpdateAsync(Callback($"1 sa?q={question.Id}&a={question.WordId}"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains($"{translation} — {word}", request.Text);
        // The same row a quiz in the other direction updates: no track per direction.
        var learned = Assert.Single(host.GetFromDb(db => db.LearnedTranslations.ToArray()));
        Assert.Equal((question.WordId, Ru, 1), (learned.WordId, learned.LanguageId, learned.WinStreakCount));
    }

    [Fact]
    public async Task Answer_ShouldShowTheTranscriptionOfTheEnglishWord_ByDefault()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));
        var question = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var transcription = host.GetFromDb(db => db.Words.Single(w => w.Id == question.WordId).Transcription);
        Assert.False(string.IsNullOrEmpty(transcription));

        await host.SendUpdateAsync(Callback($"1 sa?q={question.Id}&a={question.WordId}"));

        Assert.Contains($"[{transcription}]", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Answer_ShouldShowTheTranscriptionOfTheTranslation_WhenTheLanguageIsLearnedFromEnglish()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.EnglishToLanguage,
        });
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));
        var question = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var word = host.GetFromDb(db => db.Words.Single(w => w.Id == question.WordId));
        var translation = host.GetFromDb(db => db.Translations
            .Single(t => t.WordId == question.WordId && t.LanguageId == Ru));
        Assert.False(string.IsNullOrEmpty(translation.Transcription));

        await host.SendUpdateAsync(Callback($"1 sa?q={question.Id}&a={question.WordId}"));

        var text = host.Requests().Last<EditMessageTextRequest>().Text;
        Assert.Contains($"[{translation.Transcription}]", text);
        Assert.DoesNotContain($"[{word.Transcription}]", text);
    }

    [Fact]
    public async Task Results_ShouldListTheTranslationFirst_InReverse()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.LanguageToEnglish,
        });
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));
        var first = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var word = host.GetFromDb(db => db.Words.Single(w => w.Id == first.WordId).Text);
        var translation = host.GetFromDb(db => db.Translations
            .Single(t => t.WordId == first.WordId && t.LanguageId == Ru).Text);
        await host.SendUpdateAsync(Callback($"1 sa?q={first.Id}&a={first.WordId}"));

        // The quiz is finished by skipping the rest.
        var left = host.GetFromDb(db => db.UserQuizQuestions.Where(q => q.Id != first.Id).OrderBy(q => q.Id).ToArray());
        foreach (var question in left)
            await host.SendUpdateAsync(Callback($"1 sa?q={question.Id}&a=0"));

        var text = host.Requests().Last<EditMessageTextRequest>().Text!;
        Assert.Contains($"{translation} — {word}", text);
        Assert.DoesNotContain($"{word} — {translation}", text);
    }

    [Fact]
    public async Task Menu_ShouldOfferToContinueTheQuiz_WhenOneIsActive()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback("m"));
        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()),
            b => b.Text == "🎯 New Quiz" && b.CallbackData == "quiz");

        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));
        await host.SendUpdateAsync(Callback("m"));

        var buttons = Buttons(host.Requests().Last<EditMessageTextRequest>());
        Assert.Contains(buttons, b => b.Text == "🎯 Continue Quiz" && b.CallbackData == "quiz");
        Assert.DoesNotContain(buttons, b => b.Text == "🎯 New Quiz");
    }

    [Fact]
    public async Task OtherModes_ShouldOpenTheListOfAlphabets()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback("m"));
        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()),
            b => b.Text == "🧩 Other modes" && b.CallbackData == "om");

        await host.SendUpdateAsync(Callback("om"));
        Assert.Equal<(string, string?)[]>(
            [("🔤 Learn the alphabet", "ab"), ("← Back", "m")],
            Buttons(host.Requests().Last<EditMessageTextRequest>()).Select(b => (b.Text, b.CallbackData)).ToArray());
    }

    [Fact]
    public async Task Alphabets_ShouldListTheDefaultLanguageFirst()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        var ka = DefaultContextData.GetWordLanguages().GetId("ka");
        await host.ExecuteInDbAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LanguageToLearnId, ka)));

        await host.SendUpdateAsync(Callback("ab"));

        var first = Buttons(host.Requests().Last<EditMessageTextRequest>()).First(b => b.CallbackData!.StartsWith("ab/t?sc="));
        Assert.Equal("📖 Georgian", first.Text);
    }

    private static string Switch(long languageId, LearningDirection direction) =>
        new CallbackRoutePath(TelegramRoutes.QuizDirection, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.Direction, (int)direction)
            .WithTranslationDirection(new SelectedTranslation(languageId));

    private static string StartQuiz(long languageId) =>
        new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
            .WithTranslationDirection(new SelectedTranslation(languageId));

    private static InlineKeyboardButton[] Buttons(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.SelectMany(r => r).ToArray();

    private static User AddUser(AppTelegramTestHost host)
    {
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.TelegramId == DefaultUser.Id).ExecuteDeleteAsync())
            .GetAwaiter().GetResult();
        var user = new User { TelegramId = DefaultUser.Id, GlobalUserId = Guid.NewGuid(), LanguageToLearnId = Ru };
        host.InsertIntoDb(user);
        return user;
    }

    private static Update Callback(string data) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            From = new TelegramUser { Id = DefaultUser.Id, FirstName = "Me" },
            Data = data,
            Message = new Message { Id = 1 },
        },
    };
}
