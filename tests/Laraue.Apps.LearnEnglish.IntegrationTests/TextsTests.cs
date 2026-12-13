using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Xunit;
using TelegramUser = Telegram.Bot.Types.User;
using User = Laraue.Apps.LearnLanguage.DataAccess.Entities.User;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// AI texts to repeat the words of the last 24 hours (LAN-55).
/// </summary>
public class TextsTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");

    [Fact]
    public async Task Open_ShouldExplainWhatIsMissing_WhenThereAreFewWords()
    {
        var generator = new FakeGenerator();
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 9, DateTime.UtcNow.AddHours(-1));
        // Older than 24 hours doesn't count.
        AddLearned(host, user, 5, DateTime.UtcNow.AddHours(-30), skip: 9);

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var request = host.Requests().Single<EditMessageTextRequest>();
        Assert.Contains("at least 10 words", request.Text);
        Assert.Contains("Now: 9", request.Text);
        Assert.DoesNotContain(Buttons(request).SelectMany(x => x), b => b.Item2!.StartsWith("1 tx/g"));
    }

    [Fact]
    public async Task Open_ShouldUseLatestQuizPair_WhenUserSavedNoPair()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LanguageToLearnId, (long?)null))).GetAwaiter().GetResult();
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = Ru,
            Status = UserQuizStatus.Finished,
            CreatedAt = DateTime.UtcNow,
            FinishedAt = DateTime.UtcNow,
        });
        AddLearned(host, user, 10, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        Assert.Contains("Selected: 10", host.Requests().Single<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Open_ShouldTickTenNewestWordsAndPage_WhenThereAreMore()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var request = host.Requests().Single<EditMessageTextRequest>();
        Assert.Contains("Selected: 10", request.Text);
        var buttons = Buttons(request);
        Assert.Equal(10, buttons.SelectMany(x => x).Count(b => b.Item1.StartsWith("✅ ")));
        Assert.Contains(("Next ➡", "tx/p?pg=1"), buttons.SelectMany(x => x));
        Assert.Equal(
            ["🎭 Poem", "📖 Story"],
            buttons.Single(r => r[0].Item2!.StartsWith("1 tx/g")).Select(b => b.Item1));
    }

    [Fact]
    public async Task Open_ShouldPutWordsWithMistakesAndSkipsFirst_AndShowTheirStats()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        var ids = host.GetFromDb(db => db.Translations.Where(t => t.LanguageId == Ru)
            .OrderBy(t => t.WordId).Select(t => t.WordId).Take(12).ToArray());
        var at = DateTime.UtcNow.AddHours(-2);
        UserQuizQuestion Question(long wordId, UserQuizQuestionStatus status) =>
            new() { WordId = wordId, Status = status, AnsweredAt = at };
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = Ru,
            Status = UserQuizStatus.Finished,
            CreatedAt = at,
            FinishedAt = at,
            UserQuizQuestions =
            [
                Question(ids[11], UserQuizQuestionStatus.Incorrect),
                Question(ids[11], UserQuizQuestionStatus.Incorrect),
                Question(ids[10], UserQuizQuestionStatus.Skipped),
                Question(ids[0], UserQuizQuestionStatus.Correct),
            ],
        });

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var buttons = Buttons(host.Requests().Single<EditMessageTextRequest>());
        var words = buttons.SelectMany(x => x).Where(b => b.Item2!.StartsWith("1 tx/t")).ToArray();
        // Twice wrong, then skipped, then the ones without mistakes by recency (the correct one among them).
        Assert.EndsWith("· 🎓 ✗2", words[0].Item1);
        Assert.EndsWith("· 🎓 ⏭1", words[1].Item1);
        Assert.Contains(words, b => b.Item1.EndsWith("· 🎓 ✓1"));
        Assert.Equal(10, words.Length);
        Assert.All(words, w => Assert.StartsWith("✅ ", w.Item1));

        // The pages are switched right under the words, then the kinds, My texts and the menu.
        var rows = buttons.Select(r => r[0].Item2!).ToArray();
        Assert.Equal(["tx/p?pg=1", "1 tx/g?k=0&pg=0", "tx/l", "m"], rows[^4..]);
    }

    [Fact]
    public async Task Toggle_ShouldUntickWord()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        var toggle = Buttons(host.Requests().Single<EditMessageTextRequest>())
            .SelectMany(x => x).First(b => b.Item1.StartsWith("✅ ")).Item2!;

        await host.SendUpdateAsync(Callback(toggle));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Selected: 9", request.Text);
        Assert.Equal(9, Buttons(request).SelectMany(x => x).Count(b => b.Item1.StartsWith("✅ ")));
    }

    [Fact]
    public async Task Generate_ShouldStoreText_AndPassDictionaryTranslations()
    {
        var generator = new FakeGenerator();
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Poem)));

        var call = Assert.Single(generator.Calls);
        Assert.Equal(GeneratedTextKind.Poem, call.Kind);
        Assert.Equal(10, call.Words.Count);
        Assert.All(call.Words, w => Assert.False(string.IsNullOrEmpty(w.Translation)));
        var stored = host.GetFromDb(db => db.GeneratedTexts.Single());
        Assert.Equal("A **poem** <b>x</b>", stored.Text);
        Assert.Equal(10, stored.WordIds.Length);
        // The marked word is bold, other tags are escaped, the glossary is the app's.
        var shown = host.Requests().Last<EditMessageTextRequest>().Text!;
        Assert.Contains("A <b>poem</b> &lt;b&gt;x&lt;/b&gt;", shown);
        Assert.Contains($"{call.Words[0].Word} — {call.Words[0].Translation}", shown);
    }

    [Fact]
    public async Task Generate_ShouldRefuseSecondTextOfTheDay()
    {
        var generator = new FakeGenerator();
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Poem)));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Story)));

        Assert.Single(generator.Calls);
        Assert.Single(host.GetFromDb(db => db.GeneratedTexts.ToArray()));
        Assert.Contains("One text a day", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Generate_ShouldAllowManyTextsADay_WhenUnlimited()
    {
        var generator = new FakeGenerator();
        using var host = GetTelegramTestHost(configureServices: services => services
            .Configure<DeepSeekOptions>(o => { o.Enabled = true; o.UnlimitedTexts = true; })
            .AddSingleton<IAiTextGenerator>(generator));
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Poem)));
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Story)));

        Assert.Equal(2, generator.Calls.Count);
        Assert.Equal(2, host.GetFromDb(db => db.GeneratedTexts.ToArray()).Length);
    }

    [Fact]
    public async Task Generate_ShouldNotSpendTheDay_WhenModelFails()
    {
        var generator = new FakeGenerator { Fail = true };
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Story)));

        Assert.Contains("try later", host.Requests().Last<EditMessageTextRequest>().Text);
        Assert.Empty(host.GetFromDb(db => db.GeneratedTexts.ToArray()));

        generator.Fail = false;
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Story)));

        Assert.Single(host.GetFromDb(db => db.GeneratedTexts.ToArray()));
    }

    private static string Generate(GeneratedTextKind kind) =>
        new CallbackRoutePath(TelegramRoutes.TextsGenerate, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.TextKind, (int)kind)
            .WithQueryParameter(ParameterNames.Page, 0);

    private static AppTelegramTestHost GetHost(FakeGenerator generator) =>
        GetTelegramTestHost(configureServices: services => services
            .Configure<DeepSeekOptions>(o => o.Enabled = true)
            .AddSingleton<IAiTextGenerator>(generator));

    private static User AddUser(AppTelegramTestHost host)
    {
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.TelegramId == DefaultUser.Id).ExecuteDeleteAsync())
            .GetAwaiter().GetResult();
        var user = new User
        {
            TelegramId = DefaultUser.Id,
            GlobalUserId = Guid.NewGuid(),
            LanguageToLearnId = Ru,
        };
        host.InsertIntoDb(user);
        return user;
    }

    private static void AddLearned(AppTelegramTestHost host, User user, int count, DateTime at, int skip = 0)
    {
        var words = host.GetFromDb(db => db.Translations
            .Where(t => t.LanguageId == Ru)
            .OrderBy(t => t.WordId)
            .Select(t => t.WordId)
            .Skip(skip)
            .Take(count)
            .ToArray());
        host.InsertRangeIntoDb(words.Select(id => new LearnedTranslation
        {
            UserId = user.Id, WordId = id, LanguageId = Ru, WinStreakCount = 3, LearnedAt = at,
        }));
    }

    private static (string, string?)[][] Buttons(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard
            .Select(row => row.Select(b => (b.Text, b.CallbackData)).ToArray())
            .ToArray();

    private static Update Callback(string data) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            From = new TelegramUser { Id = DefaultUser.Id, FirstName = "Me" },
            Data = data,
            Message = new Message { Id = 1 },
        },
    };

    private sealed class FakeGenerator : IAiTextGenerator
    {
        public bool Fail { get; set; }

        public List<(GeneratedTextKind Kind, IReadOnlyList<TextWord> Words)> Calls { get; } = [];

        public Task<string> GenerateAsync(
            GeneratedTextKind kind,
            string translationLanguage,
            IReadOnlyList<TextWord> words,
            CancellationToken ct = default)
        {
            if (Fail)
                throw new AiTextGenerationException("fail");

            Calls.Add((kind, words));
            return Task.FromResult("A **poem** <b>x</b>");
        }
    }
}
