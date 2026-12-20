using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Apps.LearnLanguage.DataAccess.Extensions;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Laraue.Apps.LearnLanguage.AppServices.Services;

public class MenuService(
    ITelegramBotClient client,
    DatabaseContext databaseContext,
    ISelectLanguageService selectLanguageService,
    IQuizService quizService,
    ITextsService textsService)
    : IMenuService
{
    
    public async Task SendMenuAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder()
            .AppendRow(Mode.SelectMode);
        
        await AppendMainMenuButtonsAsync(tmb, replyData.UserId, ct);

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task StartAsync(
        Guid userId,
        long telegramId,
        CancellationToken ct = default)
    {
        // Send welcome message
        var tmb = new TelegramMessageBuilder()
            .AppendRow(Menu.Start);

        var isNewUser = !await databaseContext.UserQuizzes.AnyAsync(q => q.UserId == userId, ct);
        if (isNewUser)
        {
            await AppendFirstQuizButtonsAsync(tmb, userId, ct);
        }
        else
        {
            await AppendMainMenuButtonsAsync(tmb, userId, ct);
        }

        await client.SendTextMessageAsync(
            telegramId,
            tmb,
            cancellationToken: ct);
    }

    public async Task StartFirstQuizAsync(
        StartQuizRequest request,
        ReplyData replyData,
        CancellationToken ct = default)
    {
        var languageToLearnId = request.LanguageToLearnId!.Value;

        // The language picked here becomes the default pair, so the user isn't asked again.
        await databaseContext.Users
            .Where(u => u.Id == replyData.UserId && u.LanguageToLearnId == null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(p => p.LanguageToLearnId, languageToLearnId), ct);

        await quizService.StartFirstQuizAsync(replyData, languageToLearnId, ct);
    }

    /// <summary>
    /// A new user gets one button to the first question: the first quiz in their default language pair, or a
    /// button per pair when it isn't known. The menu stays available.
    /// </summary>
    private async Task AppendFirstQuizButtonsAsync(
        TelegramMessageBuilder tmb,
        Guid userId,
        CancellationToken ct)
    {
        var languageToLearnId = await databaseContext.Users
            .Where(u => u.Id == userId)
            .Select(u => u.LanguageToLearnId)
            .FirstOrDefaultAsync(ct);

        var route = new CallbackRoutePath(TelegramRoutes.StartFirstQuiz, RouteMethod.Post);

        tmb.AppendRow();
        if (languageToLearnId is not null)
        {
            tmb.AppendRow(string.Format(Menu.FirstQuizOffer, QuizService.FirstQuizQuestionsCount));
            tmb.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    string.Format(Buttons.StartFirstQuiz, QuizService.FirstQuizQuestionsCount),
                    route.WithTranslationDirection(new SelectedTranslation(languageToLearnId)))
            ]);
        }
        else
        {
            tmb.AppendRow(string.Format(Menu.FirstQuizSelectLanguage, QuizService.FirstQuizQuestionsCount));
            await selectLanguageService.AppendLanguagePairButtonsAsync(tmb, route, userId, currentLanguageId: null, onlyLanguageIds: null, showDirection: true, ct);
        }

        tmb.AddMainMenuButton();
    }

    private async Task AppendMainMenuButtonsAsync(
        TelegramMessageBuilder telegramMessageBuilder,
        Guid userId,
        CancellationToken ct)
    {
        // The quiz which was started and not finished is continued from the menu, a new one is offered otherwise.
        var hasActiveQuiz = await databaseContext.UserQuizzes
            .AnyAsync(q => q.UserId == userId && q.Status == UserQuizStatus.Active, ct);
        telegramMessageBuilder
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    hasActiveQuiz ? QuizMode.ContinueButtonName : QuizMode.ButtonName, TelegramRoutes.CurrentQuiz)
            ]);

        // The modes besides the quiz live in their own screen. The alphabet is always there, so is the screen.
        // The texts check stays: it unlocks the texts for good when the user has the words for one.
        await textsService.IsAvailableAsync(userId, ct);
        telegramMessageBuilder.AddInlineKeyboardButtons([
            InlineKeyboardButton.WithCallbackData(Buttons.OtherModes, TelegramRoutes.OtherModes)
        ]);

        telegramMessageBuilder
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(Buttons.Results, TelegramRoutes.Results)
            ])
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    Buttons.Settings, TelegramRoutes.Settings)
            ]);
    }

    public async Task SendOtherModesAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder().AppendRow(Buttons.OtherModes);

        tmb.AddInlineKeyboardButtons([
            InlineKeyboardButton.WithCallbackData(Resources.Alphabet.ButtonName, TelegramRoutes.Alphabet)
        ]);

        // The AI texts are offered to who has written one or has the words for one (LAN-55).
        if (await textsService.IsAvailableAsync(replyData.UserId, ct))
        {
            tmb.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(AiTexts.Button, TelegramRoutes.Texts)
            ]);
        }

        tmb.AddBackMenuButton(TelegramRoutes.Menu);

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task SendResultsAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder()
            .AppendRow(Buttons.Results)
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(Buttons.Stat, TelegramRoutes.Stat)
            ])
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(Buttons.Achievements, TelegramRoutes.Achievements)
            ])
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(Buttons.Leaderboard, TelegramRoutes.Leaderboard)
            ])
            .AddBackMenuButton(TelegramRoutes.Menu);

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }
}
