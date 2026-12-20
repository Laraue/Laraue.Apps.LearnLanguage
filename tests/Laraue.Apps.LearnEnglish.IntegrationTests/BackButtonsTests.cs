using Laraue.Apps.LearnLanguage.DataAccess;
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
/// The screens opened from another one have a Back button to it, not only the Menu one (LAN-65).
/// </summary>
public class BackButtonsTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");

    [Theory]
    [InlineData("stat", "rs")]
    [InlineData("lb", "rs")]
    [InlineData("achs", "rs")]
    [InlineData("achs/l", "achs")]
    [InlineData("rs", "m")]
    [InlineData("om", "m")]
    [InlineData("s", "m")]
    [InlineData("s/ils", "s")]
    [InlineData("s/lls", "s")]
    [InlineData("qa", "quiz")]
    [InlineData("ts", "qa")]
    [InlineData("cs", "qa")]
    [InlineData("quiz/pairs", "quiz")]
    [InlineData("ab", "om")]
    public async Task Screen_ShouldHaveABackButtonToTheScreenItWasOpenedFrom(string route, string backRoute)
    {
        using var host = GetTelegramTestHost();
        host.ExecuteInDbAsync(db => db.Users.Where(u => u.TelegramId == DefaultUser.Id).ExecuteDeleteAsync())
            .GetAwaiter().GetResult();
        host.InsertIntoDb(new User { TelegramId = DefaultUser.Id, GlobalUserId = Guid.NewGuid(), LanguageToLearnId = Ru });

        await host.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = new TelegramUser { Id = DefaultUser.Id, FirstName = "Me" },
                Data = $"{route}?lt={Ru}",
                Message = new Message { Id = 1 },
            },
        });

        var request = host.Requests().Last<EditMessageTextRequest>();
        var back = ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.SelectMany(r => r)
            .Single(b => b.Text.StartsWith("← "));
        Assert.Equal(backRoute, back.CallbackData!.Split('?')[0]);
    }
}
