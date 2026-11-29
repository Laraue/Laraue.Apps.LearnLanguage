namespace Laraue.Apps.LearnLanguage.AppServices.Options;

public class BotProfileOptions
{
    /// <summary>
    /// Set the bot's name and descriptions from <see cref="Services.BotProfile.BotProfileTexts"/> when the host
    /// starts. Off by default: the same code runs local test bots, which must keep their own names.
    /// </summary>
    public bool Apply { get; set; }

    /// <summary>
    /// The longest "retry after" from Telegram worth waiting for while the bot runs. A longer one stops the
    /// update, and the next start goes on from where it stopped.
    /// </summary>
    public TimeSpan MaxRetryAfter { get; set; } = TimeSpan.FromMinutes(10);
}
