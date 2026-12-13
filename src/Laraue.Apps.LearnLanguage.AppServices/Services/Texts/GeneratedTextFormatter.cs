using System.Net;
using System.Text.RegularExpressions;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

/// <summary>
/// Turns the model's text into a Telegram HTML message: the words it marked with double asterisks become bold.
/// </summary>
public static partial class GeneratedTextFormatter
{
    public static string ToHtml(string text)
    {
        // Everything but the markers is escaped first, so the model can't inject tags.
        var html = Marked().Replace(WebUtility.HtmlEncode(text), "<b>$1</b>");

        // A marker the model left open, or one cut off by the length limit, is dropped.
        return html.Replace("**", string.Empty);
    }

    [GeneratedRegex(@"\*\*([^*\r\n]+?)\*\*")]
    private static partial Regex Marked();
}
