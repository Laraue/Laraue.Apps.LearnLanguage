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
    public async Task Screen_ShouldKeepASelectedTopic_EvenWhenItIsOutOfTheTop_AndLetUnselectIt()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        // The topic without words is out of the 30 topics with the most words once the others have a word each.
        var topicIds = host.GetFromDb(db => db.Topics.OrderBy(t => t.Order).Select(t => t.Id).ToArray());
        var wordId = host.GetFromDb(db => new[] { db.Words.OrderBy(w => w.Id).Select(w => w.Id).First() })[0];
        Assert.True(topicIds.Length > 30);
        foreach (var topicId in topicIds.Take(30))
            host.InsertIntoDb(new WordTopic { WordId = wordId, TopicId = topicId });
        var rareTopic = host.GetFromDb(db => db.Topics.Where(t => t.Id == topicIds.Last())
            .Select(t => new { t.Id, t.Name }).First());
        host.InsertIntoDb(new UserQuizTopic { UserId = user.Id, LanguageId = Ru, TopicId = rareTopic.Id });

        await host.SendUpdateAsync(Callback($"ts?lt={Ru}"));

        var request = host.Requests().Last<EditMessageTextRequest>();
        var button = Assert.Single(Buttons(request), b => b.Text == $"✅ {rareTopic.Name} (0)");
        Assert.Contains($"<b>{rareTopic.Name}</b>", request.Text);

        await host.SendUpdateAsync(Callback(button.CallbackData!));

        Assert.Empty(host.GetFromDb(db => db.UserQuizTopics.ToArray()));
        Assert.DoesNotContain(Buttons(host.Requests().Last<EditMessageTextRequest>()),
            b => b.Text.Contains(rareTopic.Name) && b.Text.StartsWith("✅"));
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
