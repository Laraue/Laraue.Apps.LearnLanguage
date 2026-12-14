using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;

public interface ISelectLanguageService
{
    Task ShowLanguageWindowOrHandleRequestAsync<TRequest>(
        TRequest request,
        string languageWindowTitle,
        string nextRoute,
        ReplyData replyData,
        Func<TRequest, ReplyData, SelectedTranslation, CancellationToken, Task> handleRequestAsync,
        CancellationToken ct = default)
        where TRequest : WithSelectedTranslationRequest;

    /// <summary>
    /// A button per language pair, the pairs the user has practised first. The pair with
    /// <paramref name="currentLanguageId"/> is marked. With <paramref name="onlyLanguageIds"/> only these pairs are
    /// listed.
    /// </summary>
    Task AppendLanguagePairButtonsAsync(
        TelegramMessageBuilder messageBuilder,
        CallbackRoutePath nextRoute,
        Guid userId,
        long? currentLanguageId,
        IReadOnlySet<long>? onlyLanguageIds,
        CancellationToken ct);

    /// <summary>
    /// The language pair list, even when the user has a default pair.
    /// </summary>
    Task ShowLanguageWindowAsync(
        string languageWindowTitle,
        string nextRoute,
        ReplyData replyData,
        CancellationToken ct = default);
}