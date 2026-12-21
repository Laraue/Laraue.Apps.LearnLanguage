using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Repositories;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;

public class SelectLanguageService(
    IUserRepository userRepository,
    IWordsRepository wordsRepository,
    ITelegramBotClient client)
    : ISelectLanguageService
{
    public async Task ShowLanguageWindowOrHandleRequestAsync<TRequest>(
        TRequest request,
        string languageWindowTitle,
        string nextRoute,
        ReplyData replyData,
        Func<TRequest, ReplyData, SelectedTranslation, CancellationToken, Task> handleRequestAsync,
        CancellationToken ct = default)
        where TRequest : WithSelectedTranslationRequest
    {
        var language = await TryGetSelectedLanguageAsync(replyData.UserId, request, ct);
        if (language is null)
        {
            await SendRequestLanguageWindowAsync(
                languageWindowTitle,
                replyData,
                new CallbackRoutePath(nextRoute),
                new CallbackRoutePath(TelegramRoutes.Menu),
                ct);
        }
        else
        {
            await handleRequestAsync(request, replyData, language, ct);
        }
    }
    
    private async Task<SelectedTranslation?> TryGetSelectedLanguageAsync(
        Guid userId,
        WithSelectedTranslationRequest selectedTranslation,
        CancellationToken ct = default)
    {
        if (selectedTranslation.LanguageToLearnId is not null)
        {
            return new SelectedTranslation(
                selectedTranslation.LanguageToLearnId);
        }
        
        var settings = await userRepository.GetSettingsAsync(userId, ct);

        return settings.LanguageToLearnId is not null
            ? new SelectedTranslation(settings.LanguageToLearnId)
            : null;
    }

    public async Task AppendLanguagePairButtonsAsync(
        TelegramMessageBuilder messageBuilder,
        CallbackRoutePath nextRoute,
        Guid userId,
        long? currentLanguageId,
        IReadOnlySet<long>? onlyLanguageIds,
        bool showDirection,
        CancellationToken ct)
    {
        var availablePairs = (await wordsRepository.GetAvailableLearningPairsAsync(ct))
            .Where(p => onlyLanguageIds is null || onlyLanguageIds.Contains(p.LanguageToLearn.Id))
            .ToList();
        var practicedIds = await userRepository.GetPracticedLanguageIdsAsync(userId, ct);
        var directions = showDirection
            ? await userRepository.GetLanguageDirectionsAsync(userId, ct)
            : new Dictionary<long, LearningDirection>();

        var immutableRoute = nextRoute.Freeze();

        // Pairs the user has practised come first, then the rest, each group by name.
        var orderedPairs = LanguageNames.OrderByName(availablePairs, p => p.LanguageToLearn.Code)
            .OrderBy(p => practicedIds.Contains(p.LanguageToLearn.Id) ? 0 : 1);
        
        foreach (var pair in orderedPairs)
        {
            var button = immutableRoute
                .WithTranslationDirection(
                    new SelectedTranslation(
                        pair.LanguageToLearn.Id))
                .ToInlineKeyboardButton(
                    (pair.LanguageToLearn.Id == currentLanguageId ? "✅ " : string.Empty)
                    + LanguageNames.Pair(pair.LanguageToLearn.Code, directions.GetValueOrDefault(pair.LanguageToLearn.Id)));
            
            messageBuilder.AddInlineKeyboardButtons([button]);
        }
    }

    public Task ShowLanguageWindowAsync(
        string languageWindowTitle,
        string nextRoute,
        CallbackRoutePath backRoute,
        ReplyData replyData,
        CancellationToken ct = default)
    {
        return SendRequestLanguageWindowAsync(
            languageWindowTitle,
            replyData,
            new CallbackRoutePath(nextRoute),
            backRoute,
            ct);
    }

    private async Task SendRequestLanguageWindowAsync(
        string windowTitle,
        ReplyData replyData,
        CallbackRoutePath nextRoute,
        CallbackRoutePath backRoute,
        CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<b>{windowTitle}</b>")
            .AppendRow()
            .Append(Mode.SelectLanguage);
        
        await AppendLanguagePairButtonsAsync(tmb, nextRoute, replyData.UserId, currentLanguageId: null, onlyLanguageIds: null, showDirection: true, ct);
        
        tmb.AddBackMenuButton(backRoute).AddMainMenuButton();
        
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }
}