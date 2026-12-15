using System.Globalization;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Apps.LearnLanguage.AppServices.Resources;

namespace Laraue.Apps.LearnLanguage.AppServices;

/// <summary>
/// Names of the dictionary's languages in the user's interface language, by their code ("ru" is "Russian" or
/// "Русский").
/// </summary>
public static class LanguageNames
{
    private const string EnglishCode = "en";

    /// <summary>
    /// The language's name, or its code when there's no name for it.
    /// </summary>
    public static string Get(string code)
    {
        return Languages.ResourceManager.GetString(code) ?? code;
    }

    /// <summary>
    /// The pair the user learns, e.g. "English → Russian".
    /// </summary>
    public static string Pair(string languageToLearnCode)
    {
        return string.Format(Languages.Pair, Get(EnglishCode), Get(languageToLearnCode));
    }

    /// <summary>
    /// The pair in the direction the user learns it: "English → Russian" or "Russian → English" (LAN-59).
    /// </summary>
    public static string Pair(string languageToLearnCode, LearningDirection direction)
    {
        return direction == LearningDirection.LanguageToEnglish
            ? string.Format(Languages.Pair, Get(languageToLearnCode), Get(EnglishCode))
            : Pair(languageToLearnCode);
    }

    /// <summary>
    /// The items in the alphabetical order of their language names in the interface language.
    /// </summary>
    public static IEnumerable<T> OrderByName<T>(IEnumerable<T> items, Func<T, string> getCode)
    {
        return items.OrderBy(x => Get(getCode(x)), StringComparer.Create(CultureInfo.CurrentUICulture, ignoreCase: true));
    }
}
