namespace Laraue.Apps.LearnLanguage.AppServices.Options;

/// <summary>
/// The DeepSeek API the bot asks to write texts for repeating words (LAN-55). The values, defaults included, are
/// in the "DeepSeek" section of appsettings.json, not here.
/// </summary>
public class DeepSeekOptions
{
    /// <summary>
    /// The texts feature is in alpha: the menu button is hidden and nothing is generated until it is switched on.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// For development: no limit of one text a day.
    /// </summary>
    public bool UnlimitedTexts { get; set; }

    /// <summary>
    /// The API key. Taken from the environment or secrets, never committed.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// The model id: "deepseek-flash" locally, "deepseek-v4-pro" in production.
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// Let the model think before it writes. A poem or a story gains little from it, and it costs seconds of
    /// waiting and many output tokens. DeepSeek thinks by default, so the request disables it explicitly.
    /// </summary>
    public bool Thinking { get; set; }

    /// <summary>
    /// The thinking effort when <see cref="Thinking"/> is on: low, high or max.
    /// </summary>
    public string ReasoningEffort { get; set; } = string.Empty;

    /// <summary>
    /// The randomness of the text. DeepSeek ignores it in thinking mode, so it's sent only when thinking is off.
    /// </summary>
    public double Temperature { get; set; }

    /// <summary>
    /// The upper bound of tokens of one answer. Raise it with <see cref="Thinking"/>, it spends tokens too.
    /// </summary>
    public int MaxTokens { get; set; }

    public int TimeoutSeconds { get; set; }
}
