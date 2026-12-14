using Laraue.Apps.LearnLanguage.AppServices;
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
/// CEFR levels and topics are kept for every learning pair apart (LAN-58).
/// </summary>
public class QuizSettingsPerPairTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");
    private static readonly long De = DefaultContextData.GetWordLanguages().GetId("de");
    private static readonly long A1 = DefaultContextData.CefrLevels.GetId("A1");

    [Fact]
    public async Task SelectingCefrLevel_ShouldAffectOnlyItsPair()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);

        await host.SendUpdateAsync(Callback(SelectCefrLevel(Ru)));

        var saved = host.GetFromDb(db => db.UserQuizCefrLevels.Single());
        Assert.Equal((user.Id, Ru, A1), (saved.UserId, saved.LanguageId, saved.CefrLevelId));

        // The other pair starts from nothing selected.
        await host.SendUpdateAsync(Callback($"cs?lt={De}"));
        Assert.DoesNotContain(ButtonTexts(host.Requests().Last<EditMessageTextRequest>()), t => t.StartsWith("✅"));

        await host.SendUpdateAsync(Callback($"cs?lt={Ru}"));
        Assert.Contains(ButtonTexts(host.Requests().Last<EditMessageTextRequest>()), t => t.StartsWith("✅ A1"));
    }

    [Fact]
    public async Task UnselectingCefrLevel_ShouldKeepTheOtherPairSelection()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(SelectCefrLevel(Ru)));
        await host.SendUpdateAsync(Callback(SelectCefrLevel(De)));

        await host.SendUpdateAsync(Callback(SelectCefrLevel(Ru, enable: false)));

        var left = Assert.Single(host.GetFromDb(db => db.UserQuizCefrLevels.ToArray()));
        Assert.Equal(De, left.LanguageId);
    }

    [Fact]
    public async Task QuizReady_ShouldCountAnswersOfTheSelectedPairOnly()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        AddQuiz(host, user, Ru, UserQuizQuestionStatus.Correct, UserQuizQuestionStatus.Correct);
        AddQuiz(host, user, De, UserQuizQuestionStatus.Correct, UserQuizQuestionStatus.Incorrect, UserQuizQuestionStatus.Skipped);

        await host.SendUpdateAsync(Callback($"quiz?lt={Ru}"));

        var text = host.Requests().Last<EditMessageTextRequest>().Text!;
        Assert.Contains("Correct: <b>2</b>", text);
        Assert.Contains("Incorrect: <b>0</b>", text);
        Assert.Contains("Skipped: <b>0</b>", text);
    }

    private static void AddQuiz(
        AppTelegramTestHost host,
        User user,
        long languageId,
        params UserQuizQuestionStatus[] answers)
    {
        var wordIds = host.GetFromDb(db => db.Translations.Where(t => t.LanguageId == languageId)
            .OrderBy(t => t.WordId).Select(t => t.WordId).Take(answers.Length).ToArray());
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = languageId,
            Status = UserQuizStatus.Finished,
            CreatedAt = DateTime.UtcNow,
            FinishedAt = DateTime.UtcNow,
            UserQuizQuestions = answers
                .Select((status, i) => new UserQuizQuestion
                {
                    WordId = wordIds[i], Status = status, OptionIds = [wordIds[i]], AnsweredAt = DateTime.UtcNow,
                })
                .ToList(),
        });
    }

    private static string[] ButtonTexts(EditMessageTextRequest request) =>
        ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.SelectMany(r => r).Select(b => b.Text).ToArray();

    private static string SelectCefrLevel(long languageId, bool enable = true) =>
        new CallbackRoutePath(TelegramRoutes.CefrLevelSelection, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.CefrLevelId, A1)
            .WithQueryParameter(ParameterNames.Enable, enable)
            .WithQueryParameter(ParameterNames.LanguageToLearn, languageId);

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
