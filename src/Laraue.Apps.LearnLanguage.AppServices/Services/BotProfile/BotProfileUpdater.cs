using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DateTime.Services.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;

/// <summary>
/// Brings the bot's name and descriptions to the texts in code. What was last set is kept in
/// <see cref="BotProfileState"/>, so a restart with nothing changed makes no Telegram calls at all, and an edit
/// sets only the fields that changed. Each field is stored right after Telegram accepts it: if a call fails, the
/// next start goes on from there.
/// </summary>
public sealed class BotProfileUpdater(
    ITelegramBotClient client,
    DatabaseContext db,
    IDateTimeProvider dateTimeProvider,
    IOptions<BotProfileOptions> options)
{
    public Task ApplyAsync(CancellationToken ct = default) => ApplyAsync(BotProfileTexts.All, ct);

    public async Task ApplyAsync(IReadOnlyList<BotProfileTexts> profiles, CancellationToken ct = default)
    {
        var states = await db.BotProfileStates.ToDictionaryAsync(x => x.LanguageCode, ct);

        foreach (var texts in profiles)
        {
            var language = texts.LanguageCode;
            if (!states.TryGetValue(language, out var state))
            {
                state = new BotProfileState { LanguageCode = language };
                states[language] = state;
                db.BotProfileStates.Add(state);
            }

            if (state.Name != texts.Name)
            {
                await CallAsync(() => client.SetMyName(texts.Name, language, ct), ct);
                state.Name = texts.Name;
                await SaveAsync(state, ct);
            }

            if (state.ShortDescription != texts.ShortDescription)
            {
                await CallAsync(() => client.SetMyShortDescription(texts.ShortDescription, language, ct), ct);
                state.ShortDescription = texts.ShortDescription;
                await SaveAsync(state, ct);
            }

            if (state.Description != texts.Description)
            {
                await CallAsync(() => client.SetMyDescription(texts.Description, language, ct), ct);
                state.Description = texts.Description;
                await SaveAsync(state, ct);
            }
        }
    }

    private Task SaveAsync(BotProfileState state, CancellationToken ct)
    {
        state.UpdatedAt = dateTimeProvider.UtcNow;
        return db.SaveChangesAsync(ct);
    }

    // Telegram rate-limits these methods: a 429 says how long to wait. The bot is already running, so a short
    // wait is fine; a long one is left to the next start (the exception goes to BotProfileService).
    private async Task CallAsync(Func<Task> call, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await call();
                return;
            }
            catch (ApiRequestException ex) when (ex.ErrorCode == 429
                && ex.Parameters?.RetryAfter is { } seconds
                && TimeSpan.FromSeconds(seconds) <= options.Value.MaxRetryAfter)
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), ct);
            }
        }
    }
}
