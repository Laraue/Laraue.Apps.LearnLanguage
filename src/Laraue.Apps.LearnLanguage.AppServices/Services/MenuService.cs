using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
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
            await selectLanguageService.AppendLanguagePairButtonsAsync(tmb, route, userId, currentLanguageId: null, onlyLanguageIds: null, ct);
        }

        tmb.AddMainMenuButton();
    }

    private async Task AppendMainMenuButtonsAsync(
        TelegramMessageBuilder telegramMessageBuilder,
        Guid userId,
        CancellationToken ct)
    {
        telegramMessageBuilder.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    QuizMode.ButtonName, TelegramRoutes.CurrentQuiz)
            ]);

        // The AI texts are offered to who has written one or has the words for one (LAN-55).
        if (await textsService.IsAvailableAsync(userId, ct))
        {
            telegramMessageBuilder.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    AiTexts.Button, TelegramRoutes.Texts)
            ]);
        }

        telegramMessageBuilder
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    Buttons.Stat, TelegramRoutes.Stat),
                InlineKeyboardButton.WithCallbackData(
                    Buttons.Achievements, TelegramRoutes.Achievements)
            ])
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    Buttons.Leaderboard, TelegramRoutes.Leaderboard)
            ])
            .AddInlineKeyboardButtons([
                InlineKeyboardButton.WithCallbackData(
                    Buttons.Settings, TelegramRoutes.Settings)
            ]);
    }
}