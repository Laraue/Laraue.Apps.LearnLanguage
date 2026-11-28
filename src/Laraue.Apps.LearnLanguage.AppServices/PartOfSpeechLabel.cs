using System.Globalization;
using System.Resources;

namespace Laraue.Apps.LearnLanguage.AppServices;

/// <summary>
/// Shows a part of speech in the user's interface language. The dictionary keeps them in English
/// ("auxiliary verb"), the resources are keyed by the same name in PascalCase ("AuxiliaryVerb").
/// </summary>
public static class PartOfSpeechLabel
{
    private static readonly ResourceManager Resources = new(
        "Laraue.Apps.LearnLanguage.AppServices.Resources.PartsOfSpeech",
        typeof(PartOfSpeechLabel).Assembly);

    /// <summary>
    /// The label for the current UI culture, or the name itself when there is no translation for it.
    /// </summary>
    public static string Get(string name)
    {
        return string.IsNullOrEmpty(name)
            ? name
            : Resources.GetString(ToKey(name), CultureInfo.CurrentUICulture) ?? name;
    }

    /// <summary>
    /// The resource key of a part of speech name: "auxiliary verb" -> "AuxiliaryVerb".
    /// </summary>
    public static string ToKey(string name)
    {
        return string.Concat(name
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }
}
