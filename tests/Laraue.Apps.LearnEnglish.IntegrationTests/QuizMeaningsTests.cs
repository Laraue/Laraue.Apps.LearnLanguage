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
/// The English meaning under a quiz question is hidden until the user turns it on for a pair (LAN-69).
/// </summary>
public class QuizMeaningsTests : IntegrationTest
{
    private static readonly long Ru = DefaultContextData.GetWordLanguages().GetId("ru");
    private static readonly long De = DefaultContextData.GetWordLanguages().GetId("de");

    [Fact]
    public async Task Question_ShouldHideTheMeaning_ByDefault()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        var meaning = FirstQuestionMeaning(host);
        Assert.False(string.IsNullOrWhiteSpace(meaning));
        Assert.DoesNotContain(Escape(meaning), host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Question_ShouldShowTheMeaning_WhenTurnedOn()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings { UserId = user.Id, LanguageId = Ru, ShowMeanings = true });

        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        Assert.Contains(Escape(FirstQuestionMeaning(host)), host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Additional_ShouldOfferToShowMeanings_AndToHideThemBack()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);

        await host.SendUpdateAsync(Callback($"qa?lt={Ru}"));
        var request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Show definitions: <b>Off</b>", request.Text);
        Assert.Contains(Buttons(request), b => b.Text == "Show definitions" && b.CallbackData == Toggle(Ru, true));

        await host.SendUpdateAsync(Callback(Toggle(Ru, true)));

        request = host.Requests().Last<EditMessageTextRequest>();
        Assert.Contains("Show definitions: <b>On</b>", request.Text);
        Assert.Contains(Buttons(request), b => b.Text == "Hide definitions" && b.CallbackData == Toggle(Ru, false));

        await host.SendUpdateAsync(Callback(Toggle(Ru, false)));

        Assert.False(Assert.Single(host.GetFromDb(db => db.UserLanguageSettings.ToArray())).ShowMeanings);
    }

    [Fact]
    public async Task Toggle_ShouldAffectOnlyItsPair_AndKeepTheDirection()
    {
        using var host = GetTelegramTestHost();
        var user = AddUser(host);
        host.InsertIntoDb(new UserLanguageSettings
        {
            UserId = user.Id, LanguageId = Ru, Direction = LearningDirection.EnglishToLanguage,
        });

        await host.SendUpdateAsync(Callback(Toggle(Ru, true)));

        var saved = Assert.Single(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        Assert.Equal((Ru, true, LearningDirection.EnglishToLanguage), (saved.LanguageId, saved.ShowMeanings, saved.Direction));

        // Changing the direction afterwards keeps the meanings on.
        await host.SendUpdateAsync(Callback(new CallbackRoutePath(TelegramRoutes.QuizDirection, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.Direction, (int)LearningDirection.LanguageToEnglish)
            .WithTranslationDirection(new SelectedTranslation(Ru))));
        saved = Assert.Single(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        Assert.Equal((true, LearningDirection.LanguageToEnglish), (saved.ShowMeanings, saved.Direction));

        await host.SendUpdateAsync(Callback($"qa?lt={De}"));
        Assert.Contains("Show definitions: <b>Off</b>", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    [Fact]
    public async Task Toggle_ShouldBeIgnored_WhileAQuizIsActive()
    {
        using var host = GetTelegramTestHost();
        AddUser(host);
        await host.SendUpdateAsync(Callback(StartQuiz(Ru)));

        await host.SendUpdateAsync(Callback(Toggle(Ru, true)));

        Assert.Empty(host.GetFromDb(db => db.UserLanguageSettings.ToArray()));
        Assert.Contains("Question 1/10", host.Requests().Last<EditMessageTextRequest>().Text);
    }

    private static string FirstQuestionMeaning(AppTelegramTestHost host)
    {
        var question = host.GetFromDb(db => db.UserQuizQuestions.OrderBy(q => q.Id).First());
        var word = host.GetFromDb(db => db.Words.Single(w => w.Id == question.WordId));
        return word.Meaning!.Trim();
    }

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static string Toggle(long languageId, bool enable) =>
        new CallbackRoutePath(TelegramRoutes.QuizMeanings, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.Enable, enable)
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
