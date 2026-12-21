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

    private static readonly (string, string) TextsButton = ("✍️ AI text from learning words", "tx");

    [Fact]
    public async Task Menu_ShouldOfferTexts_WhenThereAreEnoughWordsForOne()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 10, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));
        await host.SendUpdateAsync(Callback(TelegramRoutes.OtherModes));

        Assert.Contains(TextsButton, Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x));
    }

    [Fact]
    public async Task TextsScreen_ShouldGoBackToOtherModes()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 10, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        Assert.Contains(Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x),
            b => b.Item1 == "← Back" && b.Item2 == "om");
    }

    [Fact]
    public async Task Menu_ShouldKeepOfferingTexts_WhenTheWordsAreGone()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 10, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));
        Assert.NotNull(host.GetFromDb(db => db.Users.Single(u => u.Id == user.Id)).TextsUnlockedAt);

        // A day later the words are out of the 24 hours.
        await host.ExecuteInDbAsync(db => db.Set<LearnedTranslation>()
            .ExecuteUpdateAsync(x => x.SetProperty(t => t.LearnedAt, DateTime.UtcNow.AddDays(-3))));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));
        await host.SendUpdateAsync(Callback(TelegramRoutes.OtherModes));

        Assert.Contains(TextsButton, Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x));
    }

    [Fact]
    public async Task Menu_ShouldOfferTexts_WhenUserHasAStory_EvenWithoutNewWords()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        host.InsertIntoDb(new GeneratedText
        {
            UserId = user.Id, Kind = GeneratedTextKind.Horror, LanguageId = Ru, Text = "A story", CreatedAt = DateTime.UtcNow.AddDays(-3),
        });

        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));
        await host.SendUpdateAsync(Callback(TelegramRoutes.OtherModes));

        Assert.Contains(TextsButton, Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x));
    }

    [Fact]
    public async Task Menu_ShouldNotOfferTexts_WhenThereAreFewWordsAndNoStory()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 9, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));

        Assert.DoesNotContain(TextsButton, Buttons(host.Requests().Single<EditMessageTextRequest>()).SelectMany(x => x));
    }

    [Fact]
    public async Task Menu_ShouldNotOfferTexts_WhenTheFeatureIsOff()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        AddLearned(host, user, 10, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Menu));

        Assert.DoesNotContain(TextsButton, Buttons(host.Requests().Single<EditMessageTextRequest>()).SelectMany(x => x));
    }

    [Fact]
    public async Task QuizResults_ShouldAnnounceTexts_WhenTheQuizBroughtEnoughWords()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddActiveQuiz(host, user, 10);

        await host.SendUpdateAsync(Callback("1 " + TelegramRoutes.FinishQuiz));

        var results = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("✨ New: AI text from the words you are learning (alpha).", results.Text);
        // The button to it is between the quiz settings and the menu.
        Assert.Equal(
            ["1 sq?lt=" + Ru, "quiz?lt=" + Ru, "tx", "m"],
            Buttons(results).Select(r => r[0].Item2!));
        Assert.Equal("✍️ AI text from learning words", Buttons(results)[2][0].Item1);
    }

    [Fact]
    public async Task QuizResults_ShouldNotAnnounceTexts_WhenThereAreFewWords()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddActiveQuiz(host, user, 6);

        await host.SendUpdateAsync(Callback("1 " + TelegramRoutes.FinishQuiz));

        var results = host.Requests().Last<EditMessageTextRequest>();
        Assert.DoesNotContain("AI text", results.Text);
        Assert.DoesNotContain(Buttons(results).SelectMany(x => x), b => b.Item2 == "tx");
    }

    [Fact]
    public async Task QuizResults_ShouldNotAnnounceTexts_WhenUserHasWrittenAStory()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        host.InsertIntoDb(new GeneratedText
        {
            UserId = user.Id, Kind = GeneratedTextKind.Horror, LanguageId = Ru, Text = "A story", CreatedAt = DateTime.UtcNow,
        });
        AddActiveQuiz(host, user, 10);

        await host.SendUpdateAsync(Callback("1 " + TelegramRoutes.FinishQuiz));

        var results = host.Requests().Last<EditMessageTextRequest>();
        Assert.DoesNotContain("AI text", results.Text);
        Assert.DoesNotContain(Buttons(results).SelectMany(x => x), b => b.Item2 == "tx");
    }

    [Fact]
    public async Task QuizResults_ShouldNotAnnounceTexts_WhenTheFeatureIsOff()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        AddActiveQuiz(host, user, 10);

        await host.SendUpdateAsync(Callback("1 " + TelegramRoutes.FinishQuiz));

        var results = host.Requests().Last<EditMessageTextRequest>();
        Assert.DoesNotContain("AI text", results.Text);
        Assert.DoesNotContain(Buttons(results).SelectMany(x => x), b => b.Item2 == "tx");
    }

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
        Assert.Contains("at least 10 different words", request.Text);
        Assert.Contains("You have 9 so far", request.Text);
        Assert.Contains("written by AI, so they can contain mistakes. This feature is in alpha", request.Text);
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
    public async Task Open_ShouldTickTenWordsAndPage_WhenThereAreMore()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var request = host.Requests().Single<EditMessageTextRequest>();
        Assert.Contains("Selected: 10 of 25 (maximum 10)", request.Text);
        Assert.Contains("ℹ️ The texts are written by AI, so they can contain mistakes. This feature is in alpha: it may change or be removed.", request.Text);
        // Each label of the legend is in its own row.
        Assert.Contains("Key:\n🎓 learned\n✓ correct\n✗ mistakes\n⏭ skipped\n\nWords you made mistakes in", request.Text);
        var buttons = Buttons(request);
        // A page lists 5 words, the 10 ticked ones are on the first two pages.
        Assert.Equal(5, buttons.SelectMany(x => x).Count(b => b.Item2!.StartsWith("1 tx/t")));
        Assert.Equal(10, host.GetFromDb(db => db.TextDrafts.Single()).WordIds.Length);
        Assert.Contains(("Next ➡", "tx/p?pg=1"), buttons.SelectMany(x => x));
        // Stories of four genres, two buttons in a row.
        Assert.Equal(
            ["📖 Everyday life", "😂 Comedy", "🔍 Detective", "😱 Horror"],
            buttons.Where(r => r[0].Item2!.StartsWith("1 tx/g")).SelectMany(r => r).Select(b => b.Item1));
        Assert.Equal(["1 tx/g?k=1&pg=0", "1 tx/g?k=2&pg=0"], buttons.First(r => r[0].Item2!.StartsWith("1 tx/g")).Select(b => b.Item2));
    }

    [Fact]
    public async Task Open_ShouldPutWordsWorthRepeatingFirst_TickThem_AndShowStats()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));
        var ids = host.GetFromDb(db => db.Translations.Where(t => t.LanguageId == Ru)
            .OrderBy(t => t.WordId).Select(t => t.WordId).Take(25).ToArray());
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
                Question(ids[24], UserQuizQuestionStatus.Incorrect),
                Question(ids[24], UserQuizQuestionStatus.Incorrect),
                Question(ids[23], UserQuizQuestionStatus.Skipped),
                Question(ids[0], UserQuizQuestionStatus.Correct),
            ],
        });

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var buttons = Buttons(host.Requests().Single<EditMessageTextRequest>());
        var words = buttons.SelectMany(x => x).Where(b => b.Item2!.StartsWith("1 tx/t")).ToArray();

        // The words most worth repeating are on top: twice wrong, then skipped, then the rest by recency.
        var texts = host.GetFromDb(db => db.Words.Where(w => ids.Contains(w.Id)).ToDictionary(w => w.Id, w => w.Text));
        var expected = new[] { ids[24], ids[23] }.Concat(ids.Take(23)).Select(id => texts[id]).ToArray();
        Assert.Equal(expected.Take(5), words.Select(w => w.Item1.Split(' ')[1]));
        Assert.EndsWith("· 🎓 ✗2", words[0].Item1);
        Assert.EndsWith("· 🎓 ⏭1", words[1].Item1);

        // Stats are shown on every page.
        var all = words.ToList();
        foreach (var pageNumber in new[] { 1, 2, 3, 4 })
        {
            await host.SendUpdateAsync(Callback($"tx/p?pg={pageNumber}"));
            all.AddRange(Buttons(host.Requests().Last<EditMessageTextRequest>())
                .SelectMany(x => x).Where(b => b.Item2!.StartsWith("1 tx/t")));
        }

        Assert.Equal(expected, all.Select(w => w.Item1.Split(' ')[1]));
        Assert.Contains(all, b => b.Item1.EndsWith("· 🎓 ✓1"));

        // The 10 ticked words, the ones with mistakes and skips among them.
        var draft = host.GetFromDb(db => db.TextDrafts.Single());
        Assert.Equal(10, draft.WordIds.Length);
        Assert.Contains(ids[24], draft.WordIds);
        Assert.Contains(ids[23], draft.WordIds);

        // The pages are switched right under the words, then the genres, My texts, back and the menu.
        var rows = buttons.Select(r => r[0].Item2!).ToArray();
        Assert.Equal(["tx/p?pg=1", "1 tx/g?k=1&pg=0"], rows[^6..^4]);
        // There is no other pair to write a text for: no language button.
        Assert.Equal(["tx/l", "om", "m"], rows[^3..]);
    }

    [Fact]
    public async Task Language_ShouldOfferOnlyPairsWithWordsForAText_AndSaveTheChosenOne()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));
        var german = DefaultContextData.GetWordLanguages().GetId("de");
        var georgian = DefaultContextData.GetWordLanguages().GetId("ka");
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1), languageId: german);
        AddLearned(host, user, 5, DateTime.UtcNow.AddHours(-1), languageId: georgian);

        // Another pair is ready, so the picker offers the switch.
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        Assert.Contains("tx/lg", Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x).Select(b => b.Item2));

        await host.SendUpdateAsync(Callback(TelegramRoutes.TextsLanguage));
        var labels = Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x).ToArray();
        // Georgian has 5 words only: it is not offered. The current pair is marked.
        Assert.Contains($"1 tx/ls?lt={german}", labels.Select(b => b.Item2));
        Assert.DoesNotContain($"1 tx/ls?lt={georgian}", labels.Select(b => b.Item2));
        Assert.StartsWith("✅ ", labels.Single(b => b.Item2 == $"1 tx/ls?lt={Ru}").Item1);
        Assert.DoesNotContain("✅", labels.Single(b => b.Item2 == $"1 tx/ls?lt={german}").Item1);

        await host.SendUpdateAsync(Callback($"1 tx/ls?lt={german}"));

        Assert.Equal(german, host.GetFromDb(db => db.Users.Single(u => u.Id == user.Id)).LanguageToLearnId);
        Assert.Contains("Selected: 10 of 12", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Language_ShouldBeOffered_WhenTheCurrentPairHasTooFewWordsButAnotherHasEnough()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 3, DateTime.UtcNow.AddHours(-1));
        var german = DefaultContextData.GetWordLanguages().GetId("de");
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1), languageId: german);

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        Assert.Contains("tx/lg", Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x).Select(b => b.Item2));
    }

    [Fact]
    public async Task Language_ShouldKeepDraftAndTextsOfEachPairApart()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));
        var german = DefaultContextData.GetWordLanguages().GetId("de");
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1), languageId: german);
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        host.InsertIntoDb(new GeneratedText
        {
            UserId = user.Id, Kind = GeneratedTextKind.Everyday, LanguageId = german, Text = "Ein Text",
            WordIds = [], CreatedAt = DateTime.UtcNow.AddDays(-2),
        });

        await host.SendUpdateAsync(Callback(TelegramRoutes.TextsList));
        Assert.DoesNotContain(
            Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x),
            b => b.Item2!.StartsWith("tx/o"));

        await host.SendUpdateAsync(Callback($"1 tx/ls?lt={german}"));
        await host.SendUpdateAsync(Callback(TelegramRoutes.TextsList));
        Assert.Single(
            Buttons(host.Requests().Last<EditMessageTextRequest>()).SelectMany(x => x),
            b => b.Item2!.StartsWith("tx/o"));

        // The ticked words of the Russian pair are still there.
        Assert.Equal(10, host.GetFromDb(db => db.TextDrafts.Single(d => d.LanguageId == Ru)).WordIds.Length);
    }

    [Fact]
    public async Task Toggle_ShouldUntickWord()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        var toggle = Buttons(host.Requests().Single<EditMessageTextRequest>())
            .SelectMany(x => x).First(b => b.Item1.StartsWith("✅ ")).Item2!;

        await host.SendUpdateAsync(Callback(toggle));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Selected: 9 of 25", request.Text);
        Assert.Equal(9, host.GetFromDb(db => db.TextDrafts.Single()).WordIds.Length);
    }

    [Fact]
    public async Task Generate_ShouldStoreText_AndPassDictionaryTranslations()
    {
        var generator = new FakeGenerator();
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 25, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Horror)));

        var call = Assert.Single(generator.Calls);
        Assert.Equal(GeneratedTextKind.Horror, call.Kind);
        Assert.Equal(GeneratedTextKind.Horror, host.GetFromDb(db => db.GeneratedTexts.Single()).Kind);
        Assert.Equal(10, call.Words.Count);
        Assert.All(call.Words, w => Assert.False(string.IsNullOrEmpty(w.Translation)));
        // The dictionary's part of speech and English meaning go to the model too.
        Assert.All(call.Words, w => Assert.False(string.IsNullOrEmpty(w.PartOfSpeech)));
        Assert.All(call.Words, w => Assert.False(string.IsNullOrEmpty(w.Meaning)));
        var stored = host.GetFromDb(db => db.GeneratedTexts.Single());
        Assert.Equal("A **poem** <b>x</b>", stored.Text);
        Assert.Equal(10, stored.WordIds.Length);
        // The marked word is bold, other tags are escaped, the glossary is the app's.
        var shown = host.Requests().Last<EditMessageTextRequest>().Text!;
        Assert.Contains("A <b>poem</b> &lt;b&gt;x&lt;/b&gt;", shown);
        Assert.Contains($"{call.Words[0].Word} — {call.Words[0].Translation}", shown);

        // Every story can be shared: the plain story, then a link to the bot tracked as the story source.
        var share = ((InlineKeyboardMarkup)host.Requests().Last<EditMessageTextRequest>().ReplyMarkup!)
            .InlineKeyboard.SelectMany(r => r).Single(b => b.Url is not null);
        Assert.Equal("📤 Share", share.Text);
        var shared = Uri.UnescapeDataString(share.Url!["https://t.me/share/url?url=".Length..]);
        Assert.Equal("😱 Horror\n\nA poem <b>x</b>\nhttps://t.me/TestBot?start=source-story", shared);

        Assert.Contains("ℹ️ Written by AI, it can contain mistakes.", shown);

        // The words under the story are alphabetical.
        var glossary = shown[(shown.IndexOf("Words and translations", StringComparison.Ordinal) + 22)..]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => x.Contains(" — "))
            .Select(x => x.Split(" — ")[0].Trim())
            .ToArray();
        Assert.Equal(10, glossary.Length);
        Assert.Equal(glossary.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase), glossary);
    }

    [Fact]
    public async Task Generate_ShouldRefuseSecondTextOfTheDay()
    {
        var generator = new FakeGenerator();
        using var host = GetHost(generator);
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Horror)));

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Everyday)));

        Assert.Single(generator.Calls);
        Assert.Single(host.GetFromDb(db => db.GeneratedTexts.ToArray()));
        // A clean screen: when the next text is possible, no words and no genres. Only My texts and the menu.
        var limit = host.Requests().Last<EditMessageTextRequest>();
        Assert.Matches(@"No more texts today\. Come back in (\d+ h \d+ min|\d+ min) \(at 00:00 UTC\)\.", limit.Text);
        Assert.DoesNotContain("Selected:", limit.Text);
        Assert.DoesNotContain("Key:", limit.Text);
        Assert.Equal(["tx/l", "om", "m"], Buttons(limit).Select(r => r.Single().Item2!));
    }

    [Fact]
    public async Task Open_ShouldShowOnlyTheLimit_WhenTodaysTextIsWritten()
    {
        using var host = GetHost(new FakeGenerator());
        var user = AddUser(host);
        AddLearned(host, user, 12, DateTime.UtcNow.AddHours(-1));
        host.InsertIntoDb(new GeneratedText
        {
            UserId = user.Id, Kind = GeneratedTextKind.Horror, LanguageId = Ru, Text = "A story", CreatedAt = DateTime.UtcNow,
        });

        await host.SendUpdateAsync(Callback(TelegramRoutes.Texts));

        var screen = host.Requests().Single<EditMessageTextRequest>();
        Assert.StartsWith("<b>AI text from learning words</b>\n\nNo more texts today.", screen.Text);
        Assert.Equal(3, Buttons(screen).Length);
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

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Horror)));
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Everyday)));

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

        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Everyday)));

        Assert.Contains("try again later", host.Requests().Last<EditMessageTextRequest>().Text);
        Assert.Empty(host.GetFromDb(db => db.GeneratedTexts.ToArray()));

        generator.Fail = false;
        await host.SendUpdateAsync(Callback(Generate(GeneratedTextKind.Everyday)));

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

    // A quiz of questions on the first words of the dictionary, finished by the "fq" callback.
    private static void AddActiveQuiz(AppTelegramTestHost host, User user, int questions)
    {
        var wordIds = host.GetFromDb(db => db.Translations.Where(t => t.LanguageId == Ru)
            .OrderBy(t => t.WordId).Select(t => t.WordId).Take(questions).ToArray());
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = Ru,
            Status = UserQuizStatus.Active,
            CreatedAt = DateTime.UtcNow,
            UserQuizQuestions = wordIds
                .Select(id => new UserQuizQuestion { WordId = id, Status = UserQuizQuestionStatus.New, OptionIds = [id] })
                .ToList(),
        });
    }

    private static void AddLearned(
        AppTelegramTestHost host,
        User user,
        int count,
        DateTime at,
        int skip = 0,
        long? languageId = null)
    {
        var language = languageId ?? Ru;
        var words = host.GetFromDb(db => db.Translations
            .Where(t => t.LanguageId == language)
            .OrderBy(t => t.WordId)
            .Select(t => t.WordId)
            .Skip(skip)
            .Take(count)
            .ToArray());
        host.InsertRangeIntoDb(words.Select(id => new LearnedTranslation
        {
            UserId = user.Id, WordId = id, LanguageId = language, WinStreakCount = 3, LearnedAt = at,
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
                throw new AiTextGenerationException(AiTextFailureReason.Request, "fail");

            Calls.Add((kind, words));
            return Task.FromResult("A **poem** <b>x</b>");
        }
    }
}
