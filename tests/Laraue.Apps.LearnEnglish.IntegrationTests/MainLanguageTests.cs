using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.DataAccess;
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
/// The pair a quiz is started in is the main language, and it can't be cleared (LAN-64).
/// </summary>
public class MainLanguageTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");
    private static readonly long De = DefaultContextData.GetWordLanguages().GetId("de");

    [Fact]
    public async Task StartQuiz_ShouldStoreThePairAsTheMainLanguage_OfAUserWithoutOne()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, languageToLearnId: null);

        await host.SendUpdateAsync(Callback($"1 sq?lt={De}"));

        Assert.Equal(De, MainLanguage(host));
    }

    [Fact]
    public async Task StartQuiz_ShouldReplaceTheMainLanguage_WhenAnotherPairIsStarted()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);

        await host.SendUpdateAsync(Callback($"1 sq?lt={De}"));

        Assert.Equal(De, MainLanguage(host));
    }

    [Fact]
    public async Task OpeningAPairWithoutStartingAQuiz_ShouldNotChangeTheMainLanguage()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);

        await host.SendUpdateAsync(Callback($"quiz?lt={De}"));
        await host.SendUpdateAsync(Callback($"qa?lt={De}"));

        Assert.Equal(Ru, MainLanguage(host));
    }

    [Fact]
    public async Task Quiz_ShouldOpenTheStartScreenAtOnce_AfterTheFirstQuizStarted()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, languageToLearnId: null);
        await host.SendUpdateAsync(Callback($"1 sq?lt={De}"));
        await host.SendUpdateAsync(Callback("1 fq"));

        await host.SendUpdateAsync(Callback("quiz"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("German → English", request.Text);
        Assert.DoesNotContain(Buttons(request), b => b.CallbackData == $"quiz?lt={Ru}");
    }

    [Fact]
    public async Task LearnLanguageSettings_ShouldMarkTheCurrentPair_AndNotOfferToClearIt()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);

        await host.SendUpdateAsync(Callback(TelegramRoutes.LearnLanguageSettings));

        var buttons = Buttons(host.Requests().Last<EditMessageTextRequest>());
        Assert.Single(buttons, b => b.Text.StartsWith("✅ ") && b.Text.Contains("Russian"));
        Assert.DoesNotContain(buttons, b => b.Text == "Not set");
        Assert.All(buttons.Where(b => b.CallbackData!.StartsWith("1 s/lls")), b => Assert.Contains("lt=", b.CallbackData));
    }

    [Fact]
    public async Task LearnLanguageSettings_ShouldIgnoreAnEmptyLanguage_FromAnOldMessage()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);

        await host.SendUpdateAsync(Callback($"1 {TelegramRoutes.LearnLanguageSettings}"));

        Assert.Equal(Ru, MainLanguage(host));
    }

    [Fact]
    public async Task LearnLanguageSettings_ShouldChangeTheMainLanguage_ToTheSelectedPair()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);

        await host.SendUpdateAsync(Callback($"1 {TelegramRoutes.LearnLanguageSettings}?lt={De}"));

        Assert.Equal(De, MainLanguage(host));
    }

    [Fact]
    public async Task FinishedQuiz_ShouldOfferTheQuizSettings_ThatOpenTheScreenThatStartsAQuiz()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, Ru);
        await host.SendUpdateAsync(Callback($"1 sq?lt={De}"));

        await host.SendUpdateAsync(Callback("1 fq"));

        var results = host.Requests().Last<EditMessageTextRequest>();
        var settings = Assert.Single(Buttons(results), b => b.Text == "⚙️ Quiz settings");
        Assert.Equal($"quiz?lt={De}", settings.CallbackData);

        await host.SendUpdateAsync(Callback(settings.CallbackData!));

        var start = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains(Buttons(start), b => b.CallbackData == $"1 sq?lt={De}");
        Assert.Contains(Buttons(start), b => b.Text == "⚙️ Quiz settings" && b.CallbackData == $"qa?lt={De}");
    }

    private static long? MainLanguage(AppTelegramTestHost host) =>
        host.GetFromDb(db => db.Users.Single(u => u.TelegramId == DefaultUser.Id)).LanguageToLearnId;

    private static InlineKeyboardButton[] Buttons(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.SelectMany(r => r).ToArray();

    private static void AddUser(AppTelegramTestHost host, long? languageToLearnId)
    {
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.TelegramId == DefaultUser.Id).ExecuteDeleteAsync())
            .GetAwaiter().GetResult();
        host.InsertIntoDb(new User
        {
            TelegramId = DefaultUser.Id, GlobalUserId = Guid.NewGuid(), LanguageToLearnId = languageToLearnId,
        });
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
