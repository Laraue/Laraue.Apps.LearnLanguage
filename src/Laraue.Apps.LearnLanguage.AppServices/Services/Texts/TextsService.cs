using Laraue.Apps.LearnLanguage.AppServices.Metrics;
using System.Net;
using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Repositories;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DataAccess.Contracts;
using Laraue.Core.DateTime.Services.Abstractions;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;
using Laraue.Telegram.NET.DataAccess.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

/// <summary>
/// The screens to pick recently learned or met words and have AI write a poem or a story with them (LAN-55).
/// Days and the 24 hours of the word pool are counted in UTC.
/// </summary>
public class TextsService(
    ITelegramBotClient client,
    DatabaseContext databaseContext,
    IAiTextGenerator generator,
    IDateTimeProvider dateTimeProvider,
    IOptions<DeepSeekOptions> options,
    LearnLanguageMetrics metrics,
    IBotUsernameProvider botUsernameProvider,
    IWordsRepository wordsRepository,
    ISelectLanguageService selectLanguageService)
    : ITextsService
{
    /// <summary>
    /// The words of the last 24 hours needed to open the screen.
    /// </summary>
    public const int MinWords = 10;

    /// <summary>
    /// How many words are ticked when the screen is opened: the most useful ones to repeat.
    /// </summary>
    public const int DefaultSelectedWords = MaxSelectedWords;

    public const int PageSize = 5;

    /// <summary>
    /// The words one story may ask for. With more of them the story gets hard to connect and the model starts to
    /// invent. It is also what is ticked by default.
    /// </summary>
    public const int MaxSelectedWords = 10;

    private const int MaxTextLength = 3300;

    public async Task<bool> IsAvailableAsync(Guid userId, CancellationToken ct = default)
    {
        if (!options.Value.Enabled)
            return false;

        // Once available, always available: the flag is a single column read, the check below runs only until then.
        if (await IsUnlockedAsync(userId, ct))
            return true;

        if (await databaseContext.GeneratedTexts.AnyAsync(x => x.UserId == userId, ct)
            || await HasEnoughWordsAsync(userId, ct))
        {
            await UnlockAsync(userId, ct);
            return true;
        }

        return false;
    }

    public async Task<bool> ShouldAnnounceAsync(Guid userId, CancellationToken ct = default)
    {
        if (!options.Value.Enabled
            || await IsUnlockedAsync(userId, ct)
            || await databaseContext.GeneratedTexts.AnyAsync(x => x.UserId == userId, ct)
            || !await HasEnoughWordsAsync(userId, ct))
        {
            return false;
        }

        // The announcement is made once: from now on the menu offers the texts.
        await UnlockAsync(userId, ct);
        return true;
    }

    private Task<bool> IsUnlockedAsync(Guid userId, CancellationToken ct) =>
        databaseContext.Users.AnyAsync(x => x.Id == userId && x.TextsUnlockedAt != null, ct);

    private Task UnlockAsync(Guid userId, CancellationToken ct)
    {
        var now = dateTimeProvider.UtcNow;
        return databaseContext.Users
            .Where(x => x.Id == userId && x.TextsUnlockedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.TextsUnlockedAt, now), ct);
    }

    private async Task<bool> HasEnoughWordsAsync(Guid userId, CancellationToken ct)
    {
        return await GetPairAsync(userId, ct) is { } pair
               && (await GetPoolAsync(userId, pair, ct)).Count >= MinWords;
    }

    public Task OpenAsync(ReplyData replyData, CancellationToken ct = default)
    {
        return RenderPickerAsync(replyData, page: 0, resetSelection: true, notice: null, ct);
    }

    public Task OpenPageAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        return RenderPickerAsync(replyData, request.Page, resetSelection: false, notice: null, ct);
    }

    public async Task ToggleWordAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        var pair = await GetPairAsync(replyData.UserId, ct);
        if (pair is not null)
        {
            var pool = await GetPoolAsync(replyData.UserId, pair.Value, ct);
            var selected = (await GetSelectionAsync(replyData.UserId, pair.Value.LanguageId, pool, ct)).ToList();

            if (pool.Contains(request.WordId))
            {
                if (!selected.Remove(request.WordId) && selected.Count < MaxSelectedWords)
                    selected.Add(request.WordId);

                await SaveSelectionAsync(replyData.UserId, pair.Value.LanguageId, selected, ct);
            }
        }

        await RenderPickerAsync(replyData, request.Page, resetSelection: false, notice: null, ct);
    }

    public async Task GenerateAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        var kind = (GeneratedTextKind)request.Kind;
        if (!Enum.IsDefined(kind))
        {
            await RenderPickerAsync(replyData, request.Page, false, null, ct);
            return;
        }

        var pair = await GetPairAsync(replyData.UserId, ct);
        if (!options.Value.Enabled || pair is null)
        {
            await RenderPickerAsync(replyData, request.Page, false, null, ct);
            return;
        }

        if (await HasTextToday(replyData.UserId, ct))
        {
            await RenderPickerAsync(replyData, request.Page, false, null, ct);
            return;
        }

        var pool = await GetPoolAsync(replyData.UserId, pair.Value, ct);
        var selected = await GetSelectionAsync(replyData.UserId, pair.Value.LanguageId, pool, ct);
        if (selected.Length == 0)
        {
            await RenderPickerAsync(replyData, request.Page, false, AiTexts.PickAtLeastOne, ct);
            return;
        }

        var words = await GetWordsAsync(selected, pair.Value, ct);

        await client.EditMessageTextAsync(
            replyData, new TelegramMessageBuilder().AppendRow(AiTexts.Writing), ParseMode.Html, cancellationToken: ct);

        string text;
        try
        {
            text = await generator.GenerateAsync(kind, pair.Value.LanguageName, words, ct);
        }
        catch (AiTextGenerationException e)
        {
            metrics.RecordTextFailed(e.Reason);
            // The day's text isn't spent: nothing is stored.
            await RenderPickerAsync(replyData, request.Page, false, AiTexts.Failed, ct);
            return;
        }

        if (text.Length > MaxTextLength)
            text = text[..MaxTextLength].TrimEnd() + "…";

        var entity = new GeneratedText
        {
            UserId = replyData.UserId,
            Kind = kind,
            LanguageId = pair.Value.LanguageId,
            Text = text,
            WordIds = selected,
            CreatedAt = dateTimeProvider.UtcNow,
        };
        databaseContext.GeneratedTexts.Add(entity);
        await databaseContext.SaveChangesAsync(ct);
        metrics.RecordTextGenerated(entity.Kind);

        await RenderTextAsync(replyData, entity, words, ct);
    }

    public async Task ListAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        var page = Math.Max(request.Page, 0);
        var pair = await GetPairAsync(replyData.UserId, ct);
        var query = databaseContext.GeneratedTexts
            .Where(x => x.UserId == replyData.UserId && (pair == null || x.LanguageId == pair.Value.LanguageId));
        var count = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip(page * PageSize)
            .Take(PageSize)
            .Select(x => new { x.Id, x.Kind, x.CreatedAt, x.Text })
            .ToListAsync(ct);

        var tmb = new TelegramMessageBuilder().AppendRow($"<b>{AiTexts.MyTexts}</b>");
        if (count == 0)
            tmb.AppendRow().AppendRow(AiTexts.NoTexts);

        foreach (var item in items)
        {
            var firstWords = string.Join(' ', item.Text.Split((char[]?)null, 5, StringSplitOptions.RemoveEmptyEntries).Take(4));
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.TextsOpen)
                    .WithQueryParameter(ParameterNames.TextId, item.Id)
                    .ToInlineKeyboardButton($"{KindIcon(item.Kind)} {item.CreatedAt:dd.MM} {firstWords}…"),
            ]);
        }

        AppendPaging(tmb, TelegramRoutes.TextsList, page, count, items);
        tmb.AddBackMenuButton(TelegramRoutes.Texts).AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task OpenLanguageAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<b>{AiTexts.Title}</b>")
            .AppendRow()
            .AppendRow(AiTexts.SelectLanguage);

        // The same list as before a quiz: the practised pairs first, the current one marked. Only the pairs a text
        // can be written for are listed.
        var current = await GetPairAsync(replyData.UserId, ct);
        await selectLanguageService.AppendLanguagePairButtonsAsync(
            tmb,
            new CallbackRoutePath(TelegramRoutes.TextsSetLanguage, RouteMethod.Post),
            replyData.UserId,
            current?.LanguageId,
            await GetReadyLanguageIdsAsync(replyData.UserId, ct),
            showDirection: false,
            ct);

        tmb.AddBackMenuButton(TelegramRoutes.Texts).AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    /// <summary>
    /// The pair is the user's saved one, so the quiz follows the choice too.
    /// </summary>
    public async Task SetLanguageAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        var pairs = await wordsRepository.GetAvailableLearningPairsAsync(ct);
        if (request.LanguageToLearnId is { } languageId && pairs.Any(x => x.LanguageToLearn.Id == languageId))
        {
            await databaseContext.Users
                .Where(x => x.Id == replyData.UserId)
                .ExecuteUpdateAsync(x => x.SetProperty(u => u.LanguageToLearnId, languageId), ct);
        }

        await RenderPickerAsync(replyData, page: 0, resetSelection: false, notice: null, ct);
    }

    public async Task OpenTextAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default)
    {
        var entity = await databaseContext.GeneratedTexts
            .FirstOrDefaultAsync(x => x.Id == request.TextId && x.UserId == replyData.UserId, ct);
        if (entity is null)
        {
            await ListAsync(replyData, new TextsRequest(), ct);
            return;
        }

        var words = await GetWordsAsync(
            entity.WordIds,
            new Pair(entity.LanguageId, await LanguageNameAsync(entity.LanguageId, ct)),
            ct);

        await RenderTextAsync(replyData, entity, words, ct);
    }

    private async Task RenderTextAsync(
        ReplyData replyData,
        GeneratedText entity,
        IReadOnlyList<TextWord> words,
        CancellationToken ct)
    {
        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<b>{KindName(entity.Kind)}</b>")
            .AppendRow()
            .AppendRow(GeneratedTextFormatter.ToHtml(entity.Text))
            .AppendRow()
            .AppendRow($"<b>{AiTexts.Glossary}</b>");

        // The translations come from the dictionary, not from the model. The words are alphabetical.
        foreach (var word in words.OrderBy(x => x.Word, StringComparer.CurrentCultureIgnoreCase))
            tmb.AppendRow($"{WebUtility.HtmlEncode(word.Word)} — {WebUtility.HtmlEncode(word.Translation)}");

        tmb.AppendRow().AppendRow($"<i>{AiTexts.StoryNotice}</i>");

        // Under every story: share it with a link to the bot.
        if (await botUsernameProvider.GetUsernameAsync(ct) is { } botUsername)
        {
            tmb.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithUrl(AiTexts.Share, GetShareUrl(entity, botUsername)),
            ]);
        }

        tmb.AddBackMenuButton(TelegramRoutes.TextsList)
            .AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    /// <summary>
    /// A Telegram share link: the genre and the story as plain text, then a link to the bot tracked as
    /// <see cref="UtmSources.Story"/>.
    /// </summary>
    private static string GetShareUrl(GeneratedText entity, string botUsername)
    {
        var story = entity.Text.Replace("**", string.Empty);
        return ShareLinks.CreateWithLinkAtEnd(botUsername, UtmSources.Story, $"{KindName(entity.Kind)}\n\n{story}");
    }

    private async Task RenderPickerAsync(
        ReplyData replyData,
        int page,
        bool resetSelection,
        string? notice,
        CancellationToken ct)
    {
        var tmb = new TelegramMessageBuilder().AppendRow($"<b>{AiTexts.Title}</b>");

        // Today's text is written: no words and no genres, only when the next one is possible (the day is UTC).
        if (await HasTextToday(replyData.UserId, ct))
        {
            var now = dateTimeProvider.UtcNow;
            tmb.AppendRow()
                .AppendRow(string.Format(AiTexts.Limit, FormatTimeLeft(now.Date.AddDays(1) - now)))
                .AddInlineKeyboardButtons([
                    new CallbackRoutePath(TelegramRoutes.TextsList).ToInlineKeyboardButton(AiTexts.MyTexts),
                ])
                .AddBackMenuButton(TelegramRoutes.OtherModes)
                .AddMainMenuButton();

            await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
            return;
        }

        var pair = await GetPairAsync(replyData.UserId, ct);
        var poolWords = pair is null ? [] : await GetPoolWordsAsync(replyData.UserId, pair.Value, ct);
        var pool = poolWords.Select(x => x.WordId).ToList();

        if (pair is null || pool.Count < MinWords)
        {
            tmb.AppendRow()
                .AppendRow(string.Format(AiTexts.NotEnough, MinWords, pool.Count))
                .AppendRow()
                .AppendRow($"<i>{AiTexts.Notice}</i>");
            await AppendLanguageButtonAsync(tmb, pair, replyData.UserId, ct);
            tmb.AddBackMenuButton(TelegramRoutes.OtherModes).AddMainMenuButton();

            await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
            return;
        }

        long[] selected;
        if (resetSelection)
        {
            selected = pool.Take(DefaultSelectedWords).ToArray();
            await SaveSelectionAsync(replyData.UserId, pair.Value.LanguageId, selected, ct);
        }
        else
        {
            selected = await GetSelectionAsync(replyData.UserId, pair.Value.LanguageId, pool, ct);
        }

        // The words most worth repeating are on top: the pool's order.
        var items = (await GetWordsWithIdsAsync(pool.ToArray(), pair.Value, ct))
            .Select(x => new PickerItem(poolWords.First(w => w.WordId == x.Id), x.Word))
            .ToList();

        var lastPage = (items.Count - 1) / PageSize;
        page = Math.Clamp(page, 0, lastPage);
        var pageItems = items.Skip(page * PageSize).Take(PageSize).ToList();

        tmb.AppendRow()
            .AppendRow(string.Format(AiTexts.Header, selected.Length, MaxSelectedWords, pool.Count))
            .AppendRow()
            .AppendRow(AiTexts.Legend);
        if (notice is not null)
            tmb.AppendRow().AppendRow($"<i>{notice}</i>");
        tmb.AppendRow().AppendRow(AiTexts.GenreHint);

        // It is AI, and it is alpha.
        tmb.AppendRow().AppendRow($"<i>{AiTexts.Notice}</i>");

        foreach (var item in pageItems)
        {
            var mark = selected.Contains(item.Stats.WordId) ? "✅" : "⬜";
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.TextsToggle, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.WordId, item.Stats.WordId)
                    .WithQueryParameter(ParameterNames.Page, page)
                    .ToInlineKeyboardButton(
                        $"{mark} {item.Word.Word} — {item.Word.Translation} · {item.Stats.Stats()}"),
            ]);
        }

        // The pages are switched right under the words.
        AppendPaging(
            tmb,
            TelegramRoutes.TextsPage,
            page,
            pool.Count,
            pageItems);

        foreach (var genres in Genres.Chunk(2))
            tmb.AddInlineKeyboardButtons(genres.Select(x => GenerateButton(KindName(x), x, page)).ToArray());

        await AppendLanguageButtonAsync(tmb, pair, replyData.UserId, ct);

        tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.TextsList).ToInlineKeyboardButton(AiTexts.MyTexts),
            ]);

        tmb.AddBackMenuButton(TelegramRoutes.OtherModes).AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    /// <summary>
    /// The button to switch the pair. It is shown only when there is another pair a text can be written for.
    /// </summary>
    private async Task AppendLanguageButtonAsync(
        TelegramMessageBuilder tmb,
        Pair? pair,
        Guid userId,
        CancellationToken ct)
    {
        if (pair is null)
            return;

        var ready = await GetReadyLanguageIdsAsync(userId, ct);
        if (!ready.Any(x => x != pair.Value.LanguageId))
            return;

        var languageCode = await databaseContext.Languages
            .Where(x => x.Id == pair.Value.LanguageId)
            .Select(x => x.Name)
            .FirstAsync(ct);
        tmb.AddInlineKeyboardButtons([
            new CallbackRoutePath(TelegramRoutes.TextsLanguage)
                .ToInlineKeyboardButton(string.Format(AiTexts.LanguageButton, LanguageNames.Pair(languageCode))),
        ]);
    }

    /// <summary>
    /// The pairs with the words for a text: <see cref="MinWords"/> learned or met in the last 24 hours.
    /// </summary>
    private async Task<HashSet<long>> GetReadyLanguageIdsAsync(Guid userId, CancellationToken ct)
    {
        var since = dateTimeProvider.UtcNow.AddHours(-24);

        var learned = await databaseContext.LearnedTranslations
            .Where(x => x.UserId == userId && x.LearnedAt >= since)
            .Select(x => new { x.LanguageId, x.WordId })
            .ToListAsync(ct);

        var met = await databaseContext.UserQuizQuestions
            .Where(x => x.Quiz.UserId == userId && x.AnsweredAt >= since)
            .Select(x => new { x.Quiz.LanguageId, x.WordId })
            .ToListAsync(ct);

        return learned.Concat(met)
            .Distinct()
            .GroupBy(x => x.LanguageId)
            .Where(g => g.Count() >= MinWords)
            .Select(g => g.Key)
            .ToHashSet();
    }

    /// <summary>
    /// "5 h 12 min", or "40 min" under an hour; at least a minute.
    /// </summary>
    private static string FormatTimeLeft(TimeSpan left)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
        return minutes < 60
            ? string.Format(AiTexts.TimeLeftMinutes, minutes)
            : string.Format(AiTexts.TimeLeft, minutes / 60, minutes % 60);
    }

    private static InlineKeyboardButton GenerateButton(string title, GeneratedTextKind kind, int page)
    {
        return new CallbackRoutePath(TelegramRoutes.TextsGenerate, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.TextKind, (int)kind)
            .WithQueryParameter(ParameterNames.Page, page)
            .ToInlineKeyboardButton(title);
    }

    /// <summary>
    /// The library's previous and next page buttons.
    /// </summary>
    private static void AppendPaging<T>(TelegramMessageBuilder tmb, string route, int page, int count, IList<T> pageData)
        where T : class
    {
        tmb.AddPaginationButtons(
            new ShortPaginatedResult<T>(page, PageSize, (page + 1) * PageSize < count, pageData),
            new CallbackRoutePath(route),
            AiTexts.Previous,
            AiTexts.Next,
            ParameterNames.Page);
    }

    private static readonly GeneratedTextKind[] Genres = Enum.GetValues<GeneratedTextKind>();

    /// <summary>
    /// The genre's name with its icon in front of it. A text saved with an unknown genre is an everyday story.
    /// </summary>
    private static string KindName(GeneratedTextKind kind) => kind switch
    {
        GeneratedTextKind.Comedy => AiTexts.GenreComedy,
        GeneratedTextKind.Detective => AiTexts.GenreDetective,
        GeneratedTextKind.Horror => AiTexts.GenreHorror,
        _ => AiTexts.GenreEveryday,
    };

    private static string KindIcon(GeneratedTextKind kind) => KindName(kind).Split(' ')[0];

    /// <summary>
    /// A word of the picker: what happened to it and how it is shown.
    /// </summary>
    private sealed record PickerItem(PoolWord Stats, TextWord Word);

    private readonly record struct Pair(long LanguageId, string LanguageName);

    /// <summary>
    /// The user's learning pair: the language of the translations shown next to the English words. It's the saved
    /// one, or, for a user who never saved a pair, the pair of their latest quiz.
    /// </summary>
    private async Task<Pair?> GetPairAsync(Guid userId, CancellationToken ct)
    {
        var languageId = await databaseContext.Users
            .Where(x => x.Id == userId)
            .Select(x => x.LanguageToLearnId)
            .FirstOrDefaultAsync(ct);

        languageId ??= await databaseContext.UserQuizzes
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.Id)
            .Select(x => (long?)x.LanguageId)
            .FirstOrDefaultAsync(ct);

        return languageId is null ? null : new Pair(languageId.Value, await LanguageNameAsync(languageId.Value, ct));
    }

    private Task<string> LanguageNameAsync(long languageId, CancellationToken ct)
    {
        return databaseContext.Languages.Where(x => x.Id == languageId).Select(x => x.Description).FirstAsync(ct);
    }

    private async Task<List<long>> GetPoolAsync(Guid userId, Pair pair, CancellationToken ct)
    {
        return (await GetPoolWordsAsync(userId, pair, ct)).Select(x => x.WordId).ToList();
    }

    /// <summary>
    /// The words the user learned or answered a quiz question about in the last 24 hours, with what happened to
    /// them. The words worth repeating come first: those with mistakes or skips, the most of them first, then the
    /// rest. Within the same count the latest come first.
    /// </summary>
    private async Task<List<PoolWord>> GetPoolWordsAsync(Guid userId, Pair pair, CancellationToken ct)
    {
        var since = dateTimeProvider.UtcNow.AddHours(-24);

        var learned = await databaseContext.LearnedTranslations
            .Where(x => x.UserId == userId && x.LanguageId == pair.LanguageId && x.LearnedAt >= since)
            .Select(x => new { x.WordId, At = x.LearnedAt!.Value })
            .ToListAsync(ct);

        var met = await databaseContext.UserQuizQuestions
            .Where(x => x.Quiz.UserId == userId && x.Quiz.LanguageId == pair.LanguageId && x.AnsweredAt >= since)
            .Select(x => new { x.WordId, x.Status, At = x.AnsweredAt!.Value })
            .ToListAsync(ct);

        var learnedIds = learned.Select(x => x.WordId).ToHashSet();

        return learned.Select(x => (x.WordId, x.At))
            .Concat(met.Select(x => (x.WordId, x.At)))
            .GroupBy(x => x.WordId)
            .Select(g => new PoolWord(
                g.Key,
                learnedIds.Contains(g.Key),
                met.Count(x => x.WordId == g.Key && x.Status == UserQuizQuestionStatus.Correct),
                met.Count(x => x.WordId == g.Key && x.Status == UserQuizQuestionStatus.Incorrect),
                met.Count(x => x.WordId == g.Key && x.Status == UserQuizQuestionStatus.Skipped),
                g.Max(x => x.At)))
            .OrderByDescending(x => x.Problems)
            .ThenByDescending(x => x.LastAt)
            .ThenBy(x => x.WordId)
            .ToList();
    }

    /// <summary>
    /// A word of the pool and why it is there: learned in the period, answered right, wrong or skipped.
    /// </summary>
    private sealed record PoolWord(long WordId, bool Learned, int Correct, int Incorrect, int Skipped, DateTime LastAt)
    {
        public int Problems => Incorrect + Skipped;

        /// <summary>
        /// "🎓 ✓2 ✗1 ⏭1": only what happened.
        /// </summary>
        public string Stats()
        {
            var parts = new List<string>();
            if (Learned)
                parts.Add("🎓");
            if (Correct > 0)
                parts.Add($"✓{Correct}");
            if (Incorrect > 0)
                parts.Add($"✗{Incorrect}");
            if (Skipped > 0)
                parts.Add($"⏭{Skipped}");

            return string.Join(' ', parts);
        }
    }

    /// <summary>
    /// The ticked words that are still in the pool, in the pool's order.
    /// </summary>
    private async Task<long[]> GetSelectionAsync(Guid userId, long languageId, List<long> pool, CancellationToken ct)
    {
        var draft = await databaseContext.TextDrafts
            .FirstOrDefaultAsync(x => x.UserId == userId && x.LanguageId == languageId, ct);
        return draft is null
            ? pool.Take(DefaultSelectedWords).ToArray()
            : pool.Where(draft.WordIds.Contains).ToArray();
    }

    private async Task SaveSelectionAsync(Guid userId, long languageId, IEnumerable<long> wordIds, CancellationToken ct)
    {
        var draft = await databaseContext.TextDrafts
            .FirstOrDefaultAsync(x => x.UserId == userId && x.LanguageId == languageId, ct);
        if (draft is null)
        {
            draft = new TextDraft { UserId = userId, LanguageId = languageId };
            databaseContext.TextDrafts.Add(draft);
        }

        draft.WordIds = wordIds.ToArray();
        draft.UpdatedAt = dateTimeProvider.UtcNow;
        await databaseContext.SaveChangesAsync(ct);
    }

    private async Task<bool> HasTextToday(Guid userId, CancellationToken ct)
    {
        if (options.Value.UnlimitedTexts)
            return false;

        var today = dateTimeProvider.UtcNow.Date;
        return await databaseContext.GeneratedTexts.AnyAsync(x => x.UserId == userId && x.CreatedAt >= today, ct);
    }

    private async Task<List<(long Id, TextWord Word)>> GetWordsWithIdsAsync(
        long[] wordIds,
        Pair pair,
        CancellationToken ct)
    {
        var rows = await databaseContext.Words
            .Where(x => wordIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Text,
                x.Meaning,
                PartOfSpeech = x.PartOfSpeech!.Name,
                Translation = x.Translations
                    .Where(t => t.LanguageId == pair.LanguageId)
                    .Select(t => t.Text)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        // Keep the order the ids came in.
        return wordIds
            .Select(id => rows.FirstOrDefault(r => r.Id == id))
            .Where(r => r is not null)
            .Select(r => (r!.Id, new TextWord(r.Text, r.Translation ?? string.Empty, r.PartOfSpeech, r.Meaning)))
            .ToList();
    }

    private async Task<List<TextWord>> GetWordsAsync(long[] wordIds, Pair pair, CancellationToken ct)
    {
        return (await GetWordsWithIdsAsync(wordIds, pair, ct)).Select(x => x.Word).ToList();
    }
}
