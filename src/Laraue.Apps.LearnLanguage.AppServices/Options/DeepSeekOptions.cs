namespace Laraue.Apps.LearnLanguage.AppServices.Options;

/// <summary>
/// The DeepSeek API the bot asks to write texts for repeating words (LAN-55).
/// </summary>
public class DeepSeekOptions
{
    /// <summary>
    /// The texts feature is in alpha: the menu button is hidden and nothing is generated until it is switched on.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The API key. Taken from the environment or secrets, never committed.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = "https://api.deepseek.com";

    /// <summary>
    /// The strongest DeepSeek model to ask. Check the id against DeepSeek's model list when changing it.
    /// </summary>
    public string Model { get; set; } = "deepseek-reasoner";

    /// <summary>
    /// The upper bound of tokens of one answer, a reasoning model spends part of them on thinking.
    /// </summary>
    public int MaxTokens { get; set; } = 4000;

    public int TimeoutSeconds { get; set; } = 120;
}
