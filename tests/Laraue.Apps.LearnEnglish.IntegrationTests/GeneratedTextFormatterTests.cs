using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

public class GeneratedTextFormatterTests
{
    [Theory]
    [InlineData("The **cat** sat on the **mat**.", "The <b>cat</b> sat on the <b>mat</b>.")]
    [InlineData("A <b>tag</b> & **word**", "A &lt;b&gt;tag&lt;/b&gt; &amp; <b>word</b>")]
    // Left open or cut off by the length limit.
    [InlineData("The **cat sat", "The cat sat")]
    [InlineData("No marks at all", "No marks at all")]
    public void ToHtml_ShouldBoldMarkedWordsAndEscapeTheRest(string text, string expected)
    {
        Assert.Equal(expected, GeneratedTextFormatter.ToHtml(text));
    }
}
