namespace Laraue.Apps.LearnLanguage.AppServices;

public class InterfaceLanguage
{
    public string Code { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public static InterfaceLanguage[] Available { get; } =
    [
        new() { Code = "en", Title = "English" },
        new() { Code = "ru", Title = "Russian" },
        // MIN-64: the two largest groups of users without a native interface. The titles are in the language
        // itself, so a user who doesn't read English still finds theirs.
        new() { Code = "uz", Title = "O‘zbekcha" },
        new() { Code = "ar", Title = "العربية" },
    ];

    public static InterfaceLanguage Default => Available[0];

    /// <summary>
    /// The interface for a Telegram language tag; only its language part counts, so "ar-SA" is Arabic.
    /// </summary>
    public static InterfaceLanguage ForCode(string? code)
    {
        var language = code?.Split('-')[0].ToLowerInvariant();
        return Available.FirstOrDefault(x => x.Code == language) ?? Default;
    }
}