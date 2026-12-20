using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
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
/// The topics screen of the quiz settings (LAN-62).
/// </summary>
public class QuizTopicsScreenTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");
    private static readonly long De = DefaultContextData.GetWordLanguages().GetId("de");

    [Fact]
    public async Task Screen_ShouldNotOfferClearAllOrTotal_WhenNothingIsSelected()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.DoesNotContain(Buttons(request), b => b.Text == "🧹 Clear all");
        Assert.DoesNotContain("Words available", request.Text);
    }

    [Fact]
    public async Task Screen_ShouldOfferTheEnabledTopicsWithWords_InTheOrderOfTheFile_ByTheInterfaceLanguage()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, "ru");
        var expected = host.GetFromDb(db => db.Topics.Where(t => t.IsEnabled && t.WordTopics.Any())
            .OrderBy(t => t.Order)
            .Select(t => new RareTopic
            {
                Id = t.Id, Name = t.Names.First(n => n.Language == "ru").Text, Count = t.WordTopics.Count,
            }).ToArray());

        await host.SendUpdateAsync(Callback($"ts?lt={Ru}", "ru"));

        var buttons = Buttons(host.Requests().Last<EditMessageTextRequest>())
            .Where(b => b.CallbackData!.StartsWith("1 ts?")).ToArray();
        Assert.Equal(expected.Select(t => $"{t.Name} ({t.Count})"), buttons.Select(b => b.Text));
    }

    [Fact]
    public async Task Screen_ShouldNotOfferADisabledTopic_ButKeepItWhenSelected_SoItCanBeUnselected()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        const long disabledId = 90001;
        host.InsertIntoDb(new Topic { Id = disabledId, Name = "disabled_topic_test", IsEnabled = false, Order = 1000 });
        try
        {
            await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));
            Assert.DoesNotContain(Buttons(host.Requests().Last<EditMessageTextRequest>()),
                b => b.Text.Contains("disabled_topic_test"));

            host.InsertIntoDb(new UserQuizTopic { UserId = user.Id, LanguageId = Ru, TopicId = disabledId });
            await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));

            var request = host.Requests().Last<EditMessageTextRequest>();
            // A topic without a name in the language shows its key.
            var button = Assert.Single(Buttons(request), b => b.Text == "✅ disabled_topic_test (0)");
            Assert.Contains("<b>disabled_topic_test</b>", request.Text);

            await host.SendUpdateAsync(Callback(button.CallbackData!));

            Assert.Empty(host.GetFromDb(db => db.UserQuizTopics.ToArray()));
            Assert.DoesNotContain(Buttons(host.Requests().Last<EditMessageTextRequest>()),
                b => b.Text.Contains("disabled_topic_test"));
        }
        finally
        {
            await host.ExecuteInDbAsync(db => db.Topics.Where(t => t.Id == disabledId).ExecuteDeleteAsync());
        }
    }

    [Fact]
    public async Task Screen_ShouldShowTheWordsOfTheWholeSelection()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        var topicIds = host.GetFromDb(db => db.Topics.OrderByDescending(t => t.WordTopics.Count)
            .Select(t => t.Id).Take(2).ToArray());
        foreach (var topicId in topicIds)
            host.InsertIntoDb(new UserQuizTopic { UserId = user.Id, LanguageId = Ru, TopicId = topicId });
        var expected = host.GetFromDb(db => new[]
        {
            db.Translations.Count(t => t.LanguageId == Ru && t.Word.Topics.Any(wt => topicIds.Contains(wt.TopicId))),
        })[0];

        await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));

        Assert.Contains($"Words available: {expected}", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task ClearAll_ShouldRemoveTheSelectionOfTheSelectedPairOnly()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        var topicIds = host.GetFromDb(db => db.Topics.OrderByDescending(t => t.WordTopics.Count)
            .Select(t => t.Id).Take(2).ToArray());
        foreach (var topicId in topicIds)
            host.InsertIntoDb(new UserQuizTopic { UserId = user.Id, LanguageId = Ru, TopicId = topicId });
        host.InsertIntoDb(new UserQuizTopic { UserId = user.Id, LanguageId = De, TopicId = topicIds[0] });
        await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));
        var clear = Assert.Single(Buttons(host.Requests().Last<EditMessageTextRequest>()), b => b.Text == "🧹 Clear all");

        await host.SendUpdateAsync(Callback(clear.CallbackData!));

        var left = Assert.Single(host.GetFromDb(db => db.UserQuizTopics.ToArray()));
        Assert.Equal(De, left.LanguageId);
        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Selected: <b>All</b>", request.Text);
        Assert.DoesNotContain(Buttons(request), b => b.Text == "🧹 Clear all");
    }

    private sealed class RareTopic
    {
        public long Id { get; init; }
        public required string Name { get; init; }
        public int Count { get; init; }
    }

    private static InlineKeyboardButton[] Buttons(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.SelectMany(r => r).ToArray();

    private static User AddUser(AppTelegramTestHost host, string? languageCode = null)
    {
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.TelegramId == DefaultUser.Id).ExecuteDeleteAsync())
            .GetAwaiter().GetResult();
        var user = new User { TelegramId = DefaultUser.Id, GlobalUserId = Guid.NewGuid(), LanguageToLearnId = Ru,
            TelegramLanguageCode = languageCode,
        };
        host.InsertIntoDb(user);
        return user;
    }

    private static Update Callback(string data, string? languageCode = null) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            From = new TelegramUser { Id = DefaultUser.Id, FirstName = "Me", LanguageCode = languageCode },
            Data = data,
            Message = new Message { Id = 1 },
        },
    };
}
