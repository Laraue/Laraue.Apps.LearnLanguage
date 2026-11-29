namespace Laraue.Apps.LearnLanguage.AppServices.Options;

public class BotProfileOptions
{
    /// <summary>
    /// Set the bot's name and descriptions from <see cref="Services.BotProfile.BotProfileTexts"/> when the host
    /// starts. Off by default: the same code runs local test bots, which must keep their own names.
    /// </summary>
    public bool Apply { get; set; }
}
