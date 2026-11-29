using Telegram.Bot;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;

/// <summary>
/// Brings the bot's name and descriptions to <see cref="BotProfileTexts.All"/>. Telegram rate-limits the set
/// methods, so each text is read first and set only when it differs: a restart with nothing changed sets nothing.
/// </summary>
public sealed class BotProfileUpdater(ITelegramBotClient client)
{
    public async Task ApplyAsync(CancellationToken ct = default)
    {
        foreach (var texts in BotProfileTexts.All)
        {
            var language = texts.LanguageCode;

            var name = await client.GetMyName(language, ct);
            if (name.Name != texts.Name)
            {
                await client.SetMyName(texts.Name, language, ct);
            }

            var shortDescription = await client.GetMyShortDescription(language, ct);
            if (shortDescription.ShortDescription != texts.ShortDescription)
            {
                await client.SetMyShortDescription(texts.ShortDescription, language, ct);
            }

            var description = await client.GetMyDescription(language, ct);
            if (description.Description != texts.Description)
            {
                await client.SetMyDescription(texts.Description, language, ct);
            }
        }
    }
}
